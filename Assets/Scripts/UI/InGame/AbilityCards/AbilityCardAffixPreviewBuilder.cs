using System.Collections.Generic;

public static class AbilityCardAffixPreviewBuilder
{
    public static void BuildPreview(
        IReadOnlyList<AbilityCardAffixRecord> equippedAffixes,
        AbilityCardAffixRecord incomingAffix,
        int replaceIndex,
        List<AbilityCardAffixRecord> output)
    {
        if (output == null)
            return;

        output.Clear();

        if (equippedAffixes != null)
        {
            for (int i = 0; i < equippedAffixes.Count; i++)
            {
                AbilityCardAffixRecord affix = equippedAffixes[i];
                if (affix == null)
                    continue;

                if (replaceIndex == i && incomingAffix != null)
                    output.Add(incomingAffix.Clone());
                else
                    output.Add(affix.Clone());
            }
        }

        if (replaceIndex < 0 && incomingAffix != null)
            output.Add(incomingAffix.Clone());
    }
}
