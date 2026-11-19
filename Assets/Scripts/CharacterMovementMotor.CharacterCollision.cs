using UnityEngine;

public sealed partial class CharacterMovementMotor
{
    static int CharacterLayers => LayerMask.GetMask("Player", "Enemy", "Ally");
    Collider[] characterContacts = new Collider[16];

    struct PlanarBody
    {
        public Collider Collider;
        public Vector3 Center;
        public float Radius, Bottom, Top;
        public Vector2 BoxExtents;
        public bool IsBox;

        public static PlanarBody Read(Collider collider)
        {
            Bounds bounds = collider.bounds;
            return new PlanarBody
            {
                Collider = collider, Center = bounds.center,
                Radius = Mathf.Max(bounds.extents.x, bounds.extents.z),
                Bottom = bounds.min.y, Top = bounds.max.y,
                IsBox = collider is BoxCollider,
                BoxExtents = new Vector2(bounds.extents.x, bounds.extents.z)
            };
        }
    }

    bool TryGetPlanarBody(out PlanarBody body)
    {
        Collider collider = Controller;
        if (!collider) collider = authoredBody ? authoredBody : ctx && ctx.ColliderRefs
            ? ctx.ColliderRefs.CharacterPositionCollider : null;
        if (!collider || !collider.enabled || !collider.gameObject.activeInHierarchy || collider.isTrigger)
        {
            body = default;
            return false;
        }
        body = PlanarBody.Read(collider);
        return body.Radius > .001f;
    }

    int QueryCharacters(PlanarBody body, Vector3 delta, int mask)
    {
        // Root-motion actors can move between physics ticks. Queries must see those changes,
        // including a recipient moved by the preceding push in this same call.
        Physics.SyncTransforms();
        Vector3 center = body.Center + delta * .5f;
        Vector3 half = new(body.Radius + Mathf.Abs(delta.x) * .5f + .02f,
            (body.Top - body.Bottom) * .5f + .02f,
            body.Radius + Mathf.Abs(delta.z) * .5f + .02f);
        int count;
        while ((count = Physics.OverlapBoxNonAlloc(center, half, characterContacts,
                   Quaternion.identity, mask, QueryTriggerInteraction.Ignore)) == characterContacts.Length)
            System.Array.Resize(ref characterContacts, characterContacts.Length * 2);
        return count;
    }

    bool ReadOtherBody(Collider collider, out PlanarBody body, out CharacterMovementMotor motor)
    {
        body = default;
        motor = null;
        if (!collider || CharacterBodySweepUtility.IsOwnedByActor(collider.transform, ActorRoot)) return false;
        Collider ownBody = Controller ? Controller : authoredBody ? authoredBody : ctx && ctx.ColliderRefs
            ? ctx.ColliderRefs.CharacterPositionCollider : null;
        if (ownBody && (Physics.GetIgnoreLayerCollision(ownBody.gameObject.layer, collider.gameObject.layer) ||
            (collider.excludeLayers.value & (1 << ownBody.gameObject.layer)) != 0)) return false;
        var owner = collider.GetComponentInParent<CharacteContext>();
        if (owner)
        {
            // Hit zones and accessories never become a second movement body for one actor.
            Collider movementBody = owner.cc ? owner.cc : owner.ColliderRefs ? owner.ColliderRefs.CharacterPositionCollider : null;
            if (collider != movementBody) return false;
            motor = owner.MovementMotor;
        }
        body = PlanarBody.Read(collider);
        return true;
    }

    static bool HeightOverlaps(PlanarBody a, PlanarBody b) =>
        a.Top > b.Bottom + .001f && b.Top > a.Bottom + .001f;

    static Vector2 XZ(Vector3 value) => new(value.x, value.z);
    static Vector3 OnPlane(Vector2 value) => new(value.x, 0, value.y);

    static bool Contact(PlanarBody source, PlanarBody target, Vector3 delta,
        float padding, out float time, out Vector3 normal, out float penetration)
    {
        time = 0; normal = Vector3.zero; penetration = 0;
        if (!HeightOverlaps(source, target)) return false;
        Vector2 offset = XZ(source.Center - target.Center);
        Vector2 travel = XZ(delta);
        if (target.IsBox)
        {
            // Conservative circle/box sweep. The world still uses its exact 3D geometry.
            Vector2 extent = target.BoxExtents + Vector2.one * (source.Radius + padding);
            if (Mathf.Abs(offset.x) < extent.x && Mathf.Abs(offset.y) < extent.y)
            {
                float x = extent.x - Mathf.Abs(offset.x), z = extent.y - Mathf.Abs(offset.y);
                normal = x < z ? new Vector3(offset.x >= 0 ? 1 : -1, 0, 0)
                    : new Vector3(0, 0, offset.y >= 0 ? 1 : -1);
                penetration = Mathf.Min(x, z);
                return travel.sqrMagnitude < .000001f || Vector3.Dot(delta, normal) < -.000001f;
            }
            float enter = 0, exit = 1;
            for (int axis = 0; axis < 2; axis++)
            {
                float velocity = travel[axis];
                if (Mathf.Abs(velocity) < .000001f)
                {
                    if (Mathf.Abs(offset[axis]) > extent[axis]) return false;
                    continue;
                }
                float near = (-extent[axis] - offset[axis]) / velocity;
                float far = (extent[axis] - offset[axis]) / velocity;
                if (near > far) (near, far) = (far, near);
                if (near > enter)
                {
                    enter = near;
                    normal = axis == 0 ? new Vector3(-Mathf.Sign(velocity), 0, 0)
                        : new Vector3(0, 0, -Mathf.Sign(velocity));
                }
                exit = Mathf.Min(exit, far);
                if (enter > exit) return false;
            }
            time = enter;
            return exit >= 0 && enter <= 1 && normal.sqrMagnitude > 0;
        }

        float radius = source.Radius + target.Radius + padding;
        float distance = offset.magnitude;
        if (distance < radius)
        {
            normal = distance > .00001f ? OnPlane(offset / distance)
                : delta.sqrMagnitude > .000001f ? -delta.normalized : Vector3.right;
            penetration = radius - distance;
            return travel.sqrMagnitude < .000001f || Vector3.Dot(delta, normal) < -.000001f;
        }
        float a = travel.sqrMagnitude, b = Vector2.Dot(offset, travel);
        if (a < .000001f || b >= 0) return false;
        float discriminant = b * b - a * (offset.sqrMagnitude - radius * radius);
        if (discriminant < 0) return false;
        time = (-b - Mathf.Sqrt(discriminant)) / a;
        if (time < 0 || time > 1) return false;
        normal = OnPlane((offset + travel * time).normalized);
        return true;
    }

    bool WorldBlocksBeforeContact(PlanarBody body, Vector3 travel, float contactTime, CharacterMovementSettings settings)
    {
        float distance = travel.magnitude * contactTime;
        if (distance <= .001f) return false;
        float inset = Mathf.Max(.01f, settings.Padding);
        float radius = Mathf.Max(.001f, body.Radius - inset);
        float half = Mathf.Max(0, (body.Top - body.Bottom) * .5f - body.Radius);
        var shape = new CharacterBodySweepShape(CharacterBodySweepKind.Capsule,
            body.Center + Vector3.up * half, body.Center - Vector3.up * half,
            radius, Vector3.zero, Quaternion.identity);
        int worldMask = settings.CollisionMask & ~settings.IgnoreLayers & ~CharacterLayers;
        float allowed = CharacterBodySweepUtility.ResolveAllowedDistance(shape, travel.normalized,
            distance, 0, worldMask, settings.Triggers, ActorRoot);
        return allowed < distance - .001f;
    }

    // Read-only counterpart to ResolveCharacterMotion for approach planning.
    // Uses the same current locomotion bodies, layer exclusions and planar contacts.
    public bool CanTranslateWithoutCharacterContact(Vector3 delta, int collisionMask, float padding, out Collider blocker)
    {
        blocker = null;
        if (!TryGetPlanarBody(out var body)) return false;
        int mask = collisionMask & CharacterLayers;
        if (Controller) mask &= ~Controller.excludeLayers.value;
        if (mask == 0) return true;
        Vector3 travel = Vector3.ProjectOnPlane(delta, Vector3.up);
        int count = QueryCharacters(body, travel, mask);
        for (int i = 0; i < count; i++)
        {
            if (!ReadOtherBody(characterContacts[i], out var other, out _) ||
                !Contact(body, other, travel, padding, out _, out _, out _)) continue;
            blocker = other.Collider;
            return false;
        }
        return true;
    }

    Vector3 ResolveCharacterMotion(PlanarBody body, Vector3 delta, CharacterMovementSettings settings, int mask, int pushDepth)
    {
        Vector3 remaining = Vector3.ProjectOnPlane(delta, Vector3.up);
        Vector3 applied = Vector3.zero;
        for (int pass = 0; pass < 6 && remaining.sqrMagnitude > .000001f; pass++)
        {
            int count = QueryCharacters(body, remaining, mask);
            float first = 2;
            Vector3 normal = Vector3.zero;
            CharacterMovementMotor recipient = null;
            int recipientLayer = 0;
            for (int i = 0; i < count; i++)
            {
                if (!ReadOtherBody(characterContacts[i], out var other, out var otherMotor) ||
                    !Contact(body, other, remaining, settings.Padding, out float time, out var direction, out _)) continue;
                if (time >= first) continue;
                first = time; normal = direction; recipient = otherMotor;
                recipientLayer = 1 << other.Collider.gameObject.layer;
            }
            if (first > 1 || WorldBlocksBeforeContact(body, remaining, first, settings))
            {
                applied += remaining;
                break;
            }
            Vector3 advance = remaining * first;
            applied += advance;
            body.Center += advance;
            remaining -= advance;
            float inward = Mathf.Max(0, -Vector3.Dot(remaining, normal));
            float pushed = 0;
            if (inward > .00001f && settings.PushCharacters && pushDepth < 4 && recipient &&
                recipient.isActiveAndEnabled && recipient.UsesPlanarCharacterCollision &&
                (settings.CharacterPushLayers & recipientLayer) != 0)
            {
                var pushSettings = CharacterMovementSettings.Default;
                pushSettings.PushCharacters = true;
                pushSettings.CharacterPushLayers = settings.CharacterPushLayers;
                Vector3 actual = recipient.MoveWithCharacters(-normal * inward, pushSettings, pushDepth + 1);
                pushed = Mathf.Clamp(Vector3.Dot(actual, -normal), 0, inward);
            }
            // Preserve tangential travel; only the part actually accepted by the recipient
            // can advance into it. A wall behind it therefore stops the attacking actor.
            remaining += normal * (inward - pushed);
        }
        return applied + Vector3.up * delta.y;
    }

    public void SeparateCharacters(int layers)
    {
        if (!planarCharacterCollision || !TryGetPlanarBody(out var body)) return;
        int mask = layers & CharacterLayers;
        if (Controller) mask &= ~Controller.excludeLayers.value;
        if (mask == 0) return;
        int count = QueryCharacters(body, Vector3.zero, mask);
        Vector3 correction = Vector3.zero;
        for (int i = 0; i < count; i++)
        {
            if (!ReadOtherBody(characterContacts[i], out var other, out _) ||
                !Contact(body, other, Vector3.zero, .002f, out _, out var normal, out float depth)) continue;
            correction += normal * depth;
            body.Center += normal * depth;
        }
        if (correction.sqrMagnitude > .000001f) Move(correction, CharacterMovementSettings.Default);
    }
}
