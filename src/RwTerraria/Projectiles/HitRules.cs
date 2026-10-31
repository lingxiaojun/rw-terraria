namespace RwTerraria.Projectiles
{
    /// <summary>按类型写死的共享免疫帧（覆盖本地免疫与默认 10 帧）。</summary>
    internal static class HitRules
    {
        internal static int? FixedImmune(int type)
        {
            switch (type)
            {
                case 286: return 5;
                case 16: return 8;
                default: return null;
            }
        }
    }
}
