namespace HyperInfinite
{
    /// <summary>
    /// Something that decides what damage reaches the Health next to it: a shield that blocks hits, or a weak
    /// moment that makes them hurt more. Health asks it about every hit before taking any.
    /// </summary>
    public interface IDamageGate
    {
        /// <summary>
        /// Return false to block the hit completely. Return true to let it through; the gate may change how much
        /// it does first (damage.Amount).
        /// </summary>
        bool Allow(ref DamageInfo damage);
    }
}
