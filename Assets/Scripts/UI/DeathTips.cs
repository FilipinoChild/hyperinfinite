using System;
using UnityEngine;

namespace HyperInfinite
{
    /// <summary>
    /// Advice for the attack that actually downed the player. DamageInfo.Source is supplied by
    /// the game's enemies, projectiles and damaging hazards. Call this immediately on death,
    /// while a Gasbag or projectile owner still exists, rather than on the next HUD frame.
    /// WarriorAI is optional (it is installed on a separate branch), so it is detected by
    /// component/name instead of adding a hard dependency to the main game.
    /// </summary>
    public static class DeathTips
    {
        const string General = "Keep moving, use your dash, and watch for attack warnings.";

        public static string From(DamageInfo damage)
        {
            GameObject source = damage.Source;
            if (!source)
            {
                if (damage.Kind == DamageKind.Hazard)
                    return "Watch for hazard warnings and move out of dangerous areas quickly.";
                if (damage.Kind == DamageKind.Burst)
                    return "Move away from swelling enemies before they explode.";
                return General;
            }

            // Resolve more specific sources before their parent enemy. Gas clouds and ricochets
            // use their own damage type, even if a Gasbag or Bigback caused the hit.
            if (Has<GasPlume>(source))
                return "Gasbag fumes linger after an explosion. Get out of the cloud quickly.";
            if (Has<CinderFissure>(source))
                return "Lava cracks brighten before erupting. Step or dash away when they glow.";
            if (Has<AcidRain>(source))
                return "Acid rain follows you. Move under cover until the storm passes.";
            if (Has<AcidPool>(source))
                return "Don't stand in green acid pools. Keep moving to avoid repeated damage.";
            if (Has<PulsatingEggs>(source))
                return "Attack pulsating eggs from a distance; they can burst and hatch enemies.";
            if (Has<TinyScuttler>(source))
                return "Tiny Scuttlers attack in swarms. Keep moving and clear them before they surround you.";

            if (Has<BigbackAI>(source))
                return damage.Kind == DamageKind.Hazard
                    ? "Don't shoot a Bigback's front plates! Ricochets can hit you. Aim for its back."
                    : "Dodge a Bigback's charge into a wall, then shoot its exposed back while it's dazed.";
            if (Has<GasbagAI>(source))
                return "Back away when Gasbags swell. Their explosions can hurt you and leave toxic gas.";
            if (Has<TunnelerAI>(source))
                return "Watch the ground for Tunnelers. Keep moving and dodge before they burst up.";
            if (Has<CoreWardenAI>(source))
                return damage.Kind == DamageKind.Hazard
                    ? "Jump over Core Warden shockwaves, or shoot the glowing vent to interrupt the surge."
                    : "Strafe the Core Warden's acid shots. Break her brood sacs to lower her shield.";
            if (Has<HiveMotherAI>(source))
                return "Keep clear of the Hive Mother's slam ring. Jump over her ground attack.";

            // No compile-time Warrior dependency: the Warrior upgrade may not be installed yet.
            if (Named(source, "Warrior") || source.GetComponent("WarriorAI") != null)
                return "Core Warden Warriors pounce in a straight line. Dodge sideways, then fire.";
            if (Has<SpitterAI>(source))
                return "Strafe Spitter acid globs, or shoot the globs out of the air.";
            if (Has<ScuttlerAI>(source))
                return "Dash sideways to avoid Scuttler pounces, then blast them before they recover.";

            // These two control movement/visibility rather than directly dealing lethal damage,
            // but are included in case their damage behavior changes later.
            if (Has<WebTrap>(source))
                return "Shoot Web Traps to break free before nearby enemies close in.";
            if (Has<SporeVent>(source))
                return "Shoot spore vents to clear the haze and keep enemies in sight.";

            // A useful fallback if an added enemy uses a descriptive name but no known component.
            if (Named(source, "Spitter") || Named(source, "Puker"))
                return "Strafe incoming acid shots and keep your distance from ranged enemies.";
            if (Named(source, "Scuttler"))
                return "Keep moving so Scuttlers can't surround you. Dash away from their pounces.";
            if (Named(source, "Bigback"))
                return "Avoid Bigback front plates. Shoot its back after dodging a charge.";
            if (Named(source, "Tunneler"))
                return "Keep moving when Tunnelers burrow toward you.";
            if (Named(source, "Gasbag"))
                return "Stay clear of Gasbag explosions and the gas they leave behind.";
            if (Named(source, "Fissure") || Named(source, "Lava"))
                return "A glowing ground crack is about to erupt. Move away from it.";
            if (Named(source, "Acid"))
                return "Get out of acid as soon as you can to avoid repeated damage.";

            if (damage.Kind == DamageKind.Hazard)
                return "Watch for environmental warning effects and move out of danger.";
            if (damage.Kind == DamageKind.Burst)
                return "Back away when an enemy starts swelling or preparing an explosion.";
            if (damage.Kind == DamageKind.Bite || damage.Kind == DamageKind.Melee)
                return "Keep your distance from melee enemies and dodge their windups.";
            return General;
        }

        static bool Has<T>(GameObject source) where T : Component =>
            source.GetComponent<T>() != null || source.GetComponentInParent<T>() != null;

        static bool Named(GameObject source, string fragment) =>
            source.name.IndexOf(fragment, StringComparison.OrdinalIgnoreCase) >= 0;
    }
}
