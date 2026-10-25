using System.Collections.Generic;

public sealed partial class InterruptionCommandController
{
    readonly List<(DefensiveParryAttack attack, int request, int life)> parryOffers = new();
    (DefensiveParryAttack attack, int request, int life) selectedOffer;
    int selectedOfferWindow = -1;

    internal void RegisterParryOffer(DefensiveParryAttack attack, int request, int life)
    {
        if (!isActiveAndEnabled || attack == null || !attack.HasParryOfferFor(playerContext, request, life)) return;
        var key = (attack, request, life);
        if (!parryOffers.Contains(key)) parryOffers.Add(key);
    }

    internal void UnregisterParryOffer(DefensiveParryAttack attack, int request, int life)
    {
        var key = (attack, request, life);
        parryOffers.Remove(key);
        if (selectedOffer.Equals(key)) ClearSelectedParryOffer();
    }

    void ClearSelectedParryOffer()
    {
        selectedOffer = default;
        selectedOfferWindow = -1;
    }

    void ClearParryOffers()
    {
        parryOffers.Clear();
        ClearSelectedParryOffer();
    }

    bool TrySelectParryOffer(out DefensiveParryAttack selected)
    {
        selected = null;
        if (!isActiveAndEnabled || !defensiveParryEnabled || playerContext == null ||
            playerContext.interruptionCommand != this) { ClearSelectedParryOffer(); return false; }
        for (int i = parryOffers.Count - 1; i >= 0; i--)
        {
            var offer = parryOffers[i];
            if (offer.attack == null || !offer.attack.HasParryOfferFor(playerContext, offer.request, offer.life))
                parryOffers.RemoveAt(i);
        }
        if (selectedOffer.attack != null && parryOffers.Contains(selectedOffer) &&
            selectedOffer.attack.EvaluateParryReadiness(playerContext, out _, out int window, out _, out _) == InterruptionCommandResult.Success &&
            window == selectedOfferWindow)
        {
            selected = selectedOffer.attack;
            return true;
        }
        ClearSelectedParryOffer();
        float bestTime = float.PositiveInfinity;
        foreach (var offer in parryOffers)
        {
            if (offer.attack.EvaluateParryReadiness(playerContext, out _, out int candidateWindow, out float time, out _) != InterruptionCommandResult.Success)
                continue;
            // List insertion order breaks equal-time ties. Do not sort/reinsert on refresh.
            if (selected != null && time >= bestTime) continue;
            selected = offer.attack;
            selectedOffer = offer;
            selectedOfferWindow = candidateWindow;
            bestTime = time;
        }
        return selected != null;
    }
}
