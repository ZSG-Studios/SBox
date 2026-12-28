#if !SERVER
using System;
using Sandbox;
using Saved = DarkRPNext.Client.DrnPhysicsVisit.Saved;
using Values = DarkRPNext.Client.DrnPhysicsOptions.Values;

namespace DarkRPNext.Client;

internal sealed class DrnPhysicsStore
{
    // Each page visit owns its own one-shot writer. No caller can supply an old ID.
    internal Guid Visit { get; } = Guid.NewGuid();
    private bool consumed;
    internal DrnPhysicsStore(bool readOnly) => consumed = readOnly;
    internal void Retire() => consumed = true;

    // Setters can synchronously reenter a different page.
    private static bool applying;

    private static Saved Read() => new(new Values(
        GamePreferences.PhysgunBeams, GamePreferences.PhysgunOutline,
        GamePreferences.PhysgunFreezeEffect, GamePreferences.PhysgunUnfreezeEffect,
        GamePreferences.OutlineWidth, GamePreferences.OutlineObscuredOpacity),
        GamePreferences.PhysgunColor, GamePreferences.PhysgunPullColor);

    private static bool Valid(Values v) => v != null &&
        float.IsFinite(v.Width) && v.Width is >= 0.05f and <= 1f &&
        float.IsFinite(v.Obscured) && v.Obscured is >= 0f and <= 1f;

    private static bool Finite(Color c) => float.IsFinite(c.r) && float.IsFinite(c.g) &&
        float.IsFinite(c.b) && float.IsFinite(c.a);

    private static bool Resolve(string raw, string edit, out string result)
    {
        result = raw;
        if (raw == null || (raw.Length != 0 &&
            (GamePreferences.ParseColor(raw) is not { } saved || !Finite(saved)))) return false;
        if (edit == null) return true;
        if (!DrnTheme.IsHex(edit) || GamePreferences.ParseColor(edit) is not { } color || !Finite(color))
            return false;
        result = GamePreferences.ColorText(color.WithAlpha(1));
        return true;
    }

    // Synchronous UI-thread callback only. The caller guards this exact review and
    // its still-authorized page, independently of the already disposed editor.
    internal bool TryApply(DrnPhysicsVisit.Review review, Func<bool> current)
    {
        if (consumed || review == null || review.Visit != Visit || Visit == Guid.Empty) return false;
        consumed = true;
        if (applying || current == null ||
            review.Expected == null || review.Proposed == null) return false;

        applying = true;
        try
        {
            var expected = review.Expected;
            var change = review.Proposed;
            var v = change.Drawing;
            if (!Valid(expected.Drawing) || !Valid(v) ||
                !Resolve(expected.Beam, change.BeamOverride, out var beam) ||
                !Resolve(expected.Pull, change.PullOverride, out var pull) ||
                (v == expected.Drawing && beam == expected.Beam && pull == expected.Pull)) return false;

            // Every setter may synchronously notify other UI. A conflict leaves
            // the actual prefix in place for the owner's fresh read.
            bool Step(Saved next, Action write)
            {
                if (next == expected) return true;
                if (!current() || Read() != expected) return false;
                write();
                if (!current() || Read() != next) return false;
                expected = next;
                return true;
            }

            return Step(expected with { Drawing = expected.Drawing with { Beams = v.Beams } },
                       () => ConsoleSystem.SetValue("sandbox.physgun_beams", v.Beams)) &&
                   Step(expected with { Drawing = expected.Drawing with { Outline = v.Outline } },
                       () => ConsoleSystem.SetValue("sandbox.physgun_outline", v.Outline)) &&
                   Step(expected with { Drawing = expected.Drawing with { Freeze = v.Freeze } },
                       () => ConsoleSystem.SetValue("sandbox.physgun_freeze_effect", v.Freeze)) &&
                   Step(expected with { Drawing = expected.Drawing with { Unfreeze = v.Unfreeze } },
                       () => ConsoleSystem.SetValue("sandbox.physgun_unfreeze_effect", v.Unfreeze)) &&
                   Step(expected with { Drawing = expected.Drawing with { Width = v.Width } },
                       () => ConsoleSystem.SetValue("sandbox.physgun_outline_width", v.Width)) &&
                   Step(expected with { Drawing = expected.Drawing with { Obscured = v.Obscured } },
                       () => ConsoleSystem.SetValue("sandbox.physgun_outline_obscured", v.Obscured)) &&
                   Step(expected with { Beam = beam },
                       () => ConsoleSystem.SetValue("sandbox.physgun_color", beam)) &&
                   Step(expected with { Pull = pull },
                       () => ConsoleSystem.SetValue("sandbox.physgun_pull_color", pull));
        }
        catch (Exception) { return false; }
        finally { applying = false; }
    }
}
#endif
