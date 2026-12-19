using System.Diagnostics;
using System.Globalization;
using System.Text;
using UnityEngine;

namespace DamageSplash.Core
{
    /// <summary>
    /// A line per number describing what the context layer made of it, for checking real
    /// combat from the log rather than by eye. Debug builds only: every call compiles away in
    /// Release. Needs Verbose on, and logs at Info because BepInEx's default disk log drops
    /// Debug. `splash trace` prints the running totals, `splash trace reset` clears them.
    /// </summary>
    public static class Trace
    {
        private static int _numbers, _withContext, _hidden, _merged, _ignored;
        private static int _sneak, _crit, _kill, _killMissed, _elemental, _dot;
        private static int _selfHits, _flashes;
        private static readonly int[] _tiers = new int[4];

        private static bool On => PluginConfig.Verbose.Value;

        [Conditional("DEBUG")]
        public static void Number(DamageText.TextType type, string text, bool mySelf, bool hasHit, HitInfo hit, Style s, Tier tier)
        {
            if (!On)
                return;
            _numbers++;
            _tiers[(int)tier]++;
            if (hasHit) _withContext++;
            if (hasHit && hit.Sneak) _sneak++;
            else if (hasHit && hit.StaggerCrit) _crit++;
            if (hasHit && hit.Elemental) _elemental++;
            if (hasHit && hit.Dot) _dot++;

            var sb = new StringBuilder(160);
            sb.Append("trace number ").Append(type).Append(" \"").Append(text).Append('"')
              .Append(mySelf ? " self" : "")
              .Append(" tier ").Append(tier);
            if (hasHit)
            {
                sb.Append(" ctx dmg ").Append(F(s.Value)).Append(" / max ").Append(F(hit.MaxHealth));
                if (hit.MaxHealth > 0f)
                    sb.Append(" (").Append(Mathf.RoundToInt(s.Value / hit.MaxHealth * 100f)).Append("%)");
                sb.Append(" type ").Append(hit.Majority);
                if (hit.Sneak) sb.Append(" SNEAK");
                if (hit.StaggerCrit) sb.Append(" CRIT");
                if (hit.Elemental) sb.Append(" elemental");
                if (hit.Dot) sb.Append(" dot");
                if (hit.AttackerIsLocal) sb.Append(" by-me");
                if (hit.TargetIsLocalPlayer) sb.Append(" on-me");
                sb.Append(" target ").Append(hit.TargetId);
            }
            else
            {
                sb.Append(" no-ctx");
            }
            sb.Append(" colour #").Append(ColorUtility.ToHtmlStringRGB(s.Color));
            DamageSplashPlugin.Log.LogInfo(sb.ToString());
        }

        [Conditional("DEBUG")]
        public static void Hidden(DamageText.TextType type, string text)
        {
            if (!On)
                return;
            _hidden++;
            DamageSplashPlugin.Log.LogInfo("trace hidden by visibility " + type + " \"" + text + "\"");
        }

        [Conditional("DEBUG")]
        public static void Merged(Splash into)
        {
            if (!On)
                return;
            _merged++;
            DamageSplashPlugin.Log.LogInfo("trace merged, running total now " + F(into.Value));
        }

        [Conditional("DEBUG")]
        public static void ContextIgnored(Vector3 textPos, Vector3 hitPos)
        {
            if (!On)
                return;
            _ignored++;
            DamageSplashPlugin.Log.LogInfo("trace context ignored: text at " + textPos + " is not the hit at " + hitPos);
        }

        [Conditional("DEBUG")]
        public static void Kill(string targetName, bool tagged, Vector3 pos)
        {
            if (!On)
                return;
            if (tagged) _kill++; else _killMissed++;
            // The game drops a number further than MaxDistance from the camera, so an untagged
            // kill out there had nothing to tag and is not a miss.
            Camera cam = Utils.GetMainCamera();
            string where = cam != null ? " at " + F(Vector3.Distance(cam.transform.position, pos)) + " m" : "";
            DamageSplashPlugin.Log.LogInfo(tagged
                ? "trace KILL on " + targetName + where
                : "trace kill NOT tagged on " + targetName + where + " (max " + F(PluginConfig.MaxDistance.Value) + " m): no number from this hit to restyle");
        }

        [Conditional("DEBUG")]
        public static void SelfHit(float taken, float maxHealth, bool flashed)
        {
            if (!On)
                return;
            _selfHits++;
            if (flashed) _flashes++;
            DamageSplashPlugin.Log.LogInfo("trace hit on me: " + F(taken) + " of " + F(maxHealth) + " ("
                + Mathf.RoundToInt(taken / maxHealth * 100f) + "%, threshold "
                + Mathf.RoundToInt(PluginConfig.EdgeFlashPercent.Value * 100f) + "%)" + (flashed ? " FLASH" : ""));
        }

#if DEBUG
        public static string Summary()
        {
            return "DamageSplash trace: " + _numbers + " numbers (" + _withContext + " with context, "
                + (_numbers - _withContext) + " without), tiers S/N/B/H " + _tiers[0] + "/" + _tiers[1] + "/" + _tiers[2] + "/" + _tiers[3]
                + ", sneak " + _sneak + ", crit " + _crit + ", kill " + _kill + " (untagged " + _killMissed + ")"
                + ", elemental " + _elemental + ", dot " + _dot + ", merged " + _merged + ", hidden " + _hidden
                + ", context ignored " + _ignored + ", hits on me " + _selfHits + " (flashed " + _flashes + ")"
                + (On ? "" : ". Verbose is off, so nothing is being counted: splash set Verbose true");
        }

        public static void Reset()
        {
            _numbers = _withContext = _hidden = _merged = _ignored = 0;
            _sneak = _crit = _kill = _killMissed = _elemental = _dot = 0;
            _selfHits = _flashes = 0;
            System.Array.Clear(_tiers, 0, _tiers.Length);
        }
#endif

        private static string F(float v)
        {
            return v.ToString("0.#", CultureInfo.InvariantCulture);
        }
    }
}
