using System;
using System.Collections.Generic;
using System.Reflection;
using DamageSplash.Core;
using HarmonyLib;
using UnityEngine;

namespace DamageSplash.Patches
{
    /// <summary>
    /// The context layer for things that are not creatures: trees, logs, rocks, ore, buildings
    /// and the other destructibles. Each shows its number from its own damage handler, on the
    /// client that owns it, after resistances and before the health is taken, so as with
    /// Character.ApplyDamage the prefix can leave the hit where the render layer will find it.
    /// All that is added is the maximum health, which is what sizes a chop by how much of the
    /// tree it took rather than by a fixed damage threshold.
    ///
    /// Read-only, and nothing here tags: a felled tree is not a kill.
    /// </summary>
    [HarmonyPatch]
    internal static class ObjectContextPatches
    {
        private static IEnumerable<MethodBase> TargetMethods()
        {
            // A missing method (renamed in a game update) is skipped rather than handed to
            // Harmony as null, which would abort PatchAll and leave the whole mod unpatched.
            var methods = new[]
            {
                AccessTools.Method(typeof(TreeBase), nameof(TreeBase.RPC_Damage)),
                AccessTools.Method(typeof(TreeLog), nameof(TreeLog.RPC_Damage)),
                AccessTools.Method(typeof(Destructible), nameof(Destructible.RPC_Damage)),
                AccessTools.Method(typeof(WearNTear), nameof(WearNTear.RPC_Damage)),
                AccessTools.Method(typeof(MineRock), nameof(MineRock.RPC_Hit)),
                // MineRock5 shows its number in DamageArea, which the support check also calls
                // when an unsupported chunk crumbles.
                AccessTools.Method(typeof(MineRock5), nameof(MineRock5.DamageArea)),
            };
            foreach (MethodInfo m in methods)
                if (m != null)
                    yield return m;
        }

        private static void Prefix(object __instance, HitData hit, object[] __args, out HitInfo __state)
        {
            // Saved and restored, as in ContextPatches, so this cannot steal an outer hit's number.
            __state = HitContext.Take();

            // Inside the game's damage path: anything escaping would cancel the hit.
            try
            {
                SetContext(__instance, hit, __args);
            }
            catch (Exception ex)
            {
                HitContext.Clear();
                Guard.Report("object damage prefix", ex);
            }
        }

        private static void Finalizer(HitInfo __state)
        {
            HitContext.Restore(__state);
        }

        private static void SetContext(object target, HitData hit, object[] args)
        {
            if (hit == null || !PluginConfig.Enabled.Value || !PluginConfig.UseHitContext.Value)
                return;

            Vector3 pos = hit.m_point;
            float maxHealth;
            switch (target)
            {
                case TreeBase tree: maxHealth = MineHealth(tree.m_health); break;
                case TreeLog log: maxHealth = MineHealth(log.m_health); break;
                case Destructible d: maxHealth = MineHealth(d.m_health); break;
                // Awake has already folded the world level into m_health.
                case WearNTear piece: maxHealth = piece.m_health; break;
                case MineRock rock: maxHealth = rock.GetHealth(); break;
                case MineRock5 ore:
                {
                    // Every chunk of an ore deposit has its own health, and the number is drawn
                    // at the chunk's centre rather than where the pickaxe landed.
                    MineRock5.HitArea area = args.Length > 0 && args[0] is int index ? ore.GetHitArea(index) : null;
                    if (area == null)
                        return;
                    maxHealth = MineHealth(ore.m_health);
                    if (ore.m_hitEffectAreaCenter && area.m_collider != null)
                        pos = area.m_collider.bounds.center;
                    break;
                }
                default:
                    return;
            }

            bool wantsAttacker = PluginConfig.Visibility.Value != PluginConfig.VisibilityAll;
            var info = new HitInfo
            {
                Pos = pos,
                // Resistances are applied after this prefix, so the damage is not known yet:
                // the number itself carries it.
                Damage = -1f,
                MaxHealth = maxHealth,
                TargetId = ((UnityEngine.Object)target).GetInstanceID(),
                AttackerIsLocal = wantsAttacker && ReferenceEquals(hit.GetAttacker(), Player.m_localPlayer),
            };
            HitContext.Classify(ref info, hit);
            HitContext.Set(info);
        }

        /// <summary>Trees, logs, rocks and the like get tougher with the world level.</summary>
        private static float MineHealth(float baseHealth)
        {
            float mult = Game.instance != null ? Game.instance.m_worldLevelMineHPMultiplier : 0f;
            return baseHealth + Game.m_worldLevel * baseHealth * mult;
        }
    }
}
