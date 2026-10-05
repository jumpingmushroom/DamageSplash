using System;
using DamageSplash.Core;
using HarmonyLib;
using UnityEngine;

namespace DamageSplash.Patches
{
    /// <summary>
    /// The render layer. AddInworldText is replaced so every number goes through the pool, and
    /// UpdateWorldTexts gets our update in front of it. Vanilla's own list is left alone, so
    /// disabling the mod mid-session hands back cleanly: vanilla numbers made after that are
    /// drawn by vanilla, ours finish their flight and go back to the pool.
    /// </summary>
    [HarmonyPatch(typeof(DamageText))]
    internal static class DamageTextPatches
    {
        [HarmonyPostfix]
        [HarmonyPatch(nameof(DamageText.Awake))]
        private static void AwakePostfix(DamageText __instance)
        {
            Fonts.Refresh();
            PluginConfig.RebindFontChoices(Fonts.Names);
            Styles.Invalidate();
            Compat.Detect();
            SplashPool.Init(__instance);
            _vanillaMaxDistance = __instance.m_maxTextDistance;
            ApplyMaxDistance();
        }

        private static float _vanillaMaxDistance = -1f;

        /// <summary>
        /// The distance cap lives in vanilla's RPC, so it is ours to set only while we draw.
        /// Disabled, yielding to another mod, or unloading: vanilla gets its own value back.
        /// </summary>
        internal static void ApplyMaxDistance(bool unloading = false)
        {
            DamageText dt = DamageText.instance;
            if (dt == null || _vanillaMaxDistance < 0f)
                return;
            bool ours = !unloading && PluginConfig.Enabled.Value && !Compat.ShouldYield;
            dt.m_maxTextDistance = ours ? PluginConfig.MaxDistance.Value : _vanillaMaxDistance;
        }

        [HarmonyPrefix]
        [HarmonyPatch(nameof(DamageText.AddInworldText))]
        private static bool AddInworldTextPrefix(DamageText __instance, DamageText.TextType type, Vector3 pos, float distance, string text, bool mySelf)
        {
            // Another damage-number mod is installed and we agreed to let it draw.
            if (!PluginConfig.Enabled.Value || !SplashPool.Ready || Compat.ShouldYield)
                return true;

            // On the client that owns the target this runs inside ApplyDamage, before the health
            // is taken, with nothing catching in between: an exception escaping here would cancel
            // the hit. If drawing fails, vanilla draws instead.
            try
            {
                Show(type, pos, distance, text, mySelf);
                return false;
            }
            catch (Exception ex)
            {
                Guard.Report("AddInworldText", ex);
                return true;
            }
        }

        private static void Show(DamageText.TextType type, Vector3 pos, float distance, string text, bool mySelf)
        {
            // "Too hard" arrives with a payload of "0" too, but it is a message, not a hit for
            // nothing, so HideZeros leaves it alone. Vanilla's busy rule still applies to it.
            if (text == "0" && ((PluginConfig.HideZeros.Value && type != DamageText.TextType.TooHard)
                || SplashPool.ActiveCount >= PluginConfig.MaxAlive.Value))
                return;

            // Matched once here and handed on: each TryMatch miss is traced.
            HitInfo hit;
            bool hasHit = HitContext.TryMatch(pos, out hit);

            if (!Allowed(type, mySelf, pos, hasHit, hit))
            {
                Trace.Hidden(type, text);
                return;
            }

            Style style = Styles.Resolve(type, text, mySelf, hasHit, hit);

            // Feed a number already floating over this victim rather than adding another. The
            // kill hook restyles whichever number this hit ended up in, merged or new, if the
            // hit turns out to have been fatal.
            int mergeKey = Merger.KeyFor(style, type, mySelf);
            Splash splash = Merger.TryMerge(style, type, mergeKey, pos);
            if (splash != null)
                Trace.Merged(splash);
            else
                splash = SplashPool.Spawn(style, style.Text, pos, distance, mergeKey);
            HitContext.SetSpawned(pos, splash);
        }

        /// <summary>
        /// Whose numbers to show. Only hits resolved on this machine can be told apart at all,
        /// so "Mine" keeps yours and anything aimed at you, and drops what arrives over the wire
        /// from someone else's fight. Your own hits on something another client owns arrive the
        /// same way, and are recognised by where they land (OutgoingHits). Blocks, heals, bonuses
        /// and "too hard" are not damage numbers and always show.
        /// </summary>
        private static bool Allowed(DamageText.TextType type, bool mySelf, Vector3 pos, bool hasHit, HitInfo hit)
        {
            string mode = PluginConfig.Visibility.Value;
            if (mode == PluginConfig.VisibilityAll)
                return true;
            if (type == DamageText.TextType.Blocked || type == DamageText.TextType.Heal
                || type == DamageText.TextType.Bonus || type == DamageText.TextType.TooHard)
                return true;
            if (mode == PluginConfig.VisibilityNone)
                return false;
            if (mySelf)
                return true;

            if (hasHit)
                return hit.AttackerIsLocal || hit.TargetIsLocalPlayer;
            return OutgoingHits.Matches(pos);
        }

        [HarmonyPrefix]
        [HarmonyPatch(nameof(DamageText.UpdateWorldTexts))]
        private static void UpdateWorldTextsPrefix(float dt)
        {
            SplashPool.Update(dt);
        }
    }
}
