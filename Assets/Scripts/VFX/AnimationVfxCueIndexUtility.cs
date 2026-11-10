// Index arithmetic only. Owners retain collection, null-entry and Undo policies.
internal static class AnimationVfxCueIndexUtility
{
    internal static int AfterMove(int index, int from, int to)
    {
        if (from < 0 || to < 0 || from == to)
            return index;
        if (index == from)
            return to;
        if (from < to && index > from && index <= to)
            return index - 1;
        if (to < from && index >= to && index < from)
            return index + 1;
        return index;
    }

    // The caller removes entries at 'removed' before shifting survivors.
    internal static int AfterRemoval(int index, int removed)
    {
        return removed >= 0 && index > removed ? index - 1 : index;
    }
}
