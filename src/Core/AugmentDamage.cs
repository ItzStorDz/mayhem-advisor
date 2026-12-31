namespace MayhemAdvisor.Core;

/// <summary>
/// Cuánto más daño hace un aumento con cada objeto, calculado con su fórmula («¡¡¡ABEJAS!!!»: 140 + 150 % de tu daño de
/// ataque + 70 % de tu poder, y aplica 4 veces los efectos al impactar al 40 %) y con las estadísticas del objeto. Antes los
/// objetos de cada carta salían solo de etiquetas generales («va de habilidades → prisa»).
/// Comprobado el 2026-12-30 con 87.461 casos de 9.007 partidas (campeón, build, objetos y aumentos descontados): por cada
/// escalón de objetos que el cálculo señala, +1,8 % ± 0,1 de daño y +0,6 ± 0,2 puntos de victorias. Las fórmulas son las de
/// la wiki y mayhemmeta (parche 16.24); si Riot cambia un número el orden de los objetos casi no se mueve.
/// </summary>
public static class AugmentDamage
{
    /// <summary>Tus estadísticas con unos objetos (nivel alto, sin contar las del campeón salvo la vida y los ataques).</summary>
    public sealed class Stats
    {
        public double Ad, Ap, As = 30, Haste, BonusHealth, Armor, Mr, Crit, CritDamage, Mana = 1000, Move, HealPower, Lethality, ArmorPen, FlatMagicPen, MagicPen;
        /// <summary>Daño al impactar por golpe, quemaduras de objetos y daño propio de los objetos en una pelea.</summary>
        public double OnHit, Burn, ItemDamage, Spellblades;
        /// <summary>¿Haces daño mágico? ¿Qué parte de tu daño es de habilidades (0-1)?</summary>
        public bool Magic;
        public double AbilityShare = 0.7;

        public double Health => BaseHealth + BonusHealth;
        public double Attacks => 0.65 * (1 + As / 100);
        public double Casts => 1 + Haste / 100;
        public double CritFactor(double extraChance = 0) => 1 + Math.Min(100, Crit + extraChance) / 100 * (0.45 + CritDamage / 100);
        double Through(double pct, double flat) => 100 / (100 + Math.Max(0, TargetResist * (1 - Math.Min(pct, 60) / 100) - flat));
        double Physical => Through(ArmorPen, Lethality);
        /// <summary>El daño de tus habilidades, de tus ataques y del conjunto (para los aumentos que multiplican el tuyo).</summary>
        public double Ability => Casts * (Magic ? (250 + 0.8 * Ap) * Through(MagicPen, FlatMagicPen) : (250 + 1.1 * Ad) * Physical);
        public double Attack => Attacks * ((BaseAd + Ad) * CritFactor() * Physical + OnHit * 0.6);
        public double Own => AbilityShare * Ability / 250 + (1 - AbilityShare) * Attack / 85;
    }

    const double BaseHealth = 2300, BaseAd = 100, TargetHealth = 2800, TargetCurrent = 1700, TargetResist = 80;

    // Daño al impactar de cada objeto, por golpe (wiki, 2026-12-30; la media entre cuerpo a cuerpo y a distancia).
    static readonly Dictionary<int, Func<Stats, double>> OnHits = new()
    {
        [3153] = _ => 0.075 * TargetCurrent,      // Espada del Rey Arruinado: 9 % / 6 % de la vida actual
        [6672] = _ => 65,                         // Matakrakens: 120-200 cada tercer golpe
        [3091] = _ => 45,                         // Al Filo de la Cordura
        [3115] = s => 15 + 0.15 * s.Ap,           // Diente de Nashor
        [3302] = s => 30 + 0.1 * (s.Ad + s.Ap),   // Terminus
        [3124] = _ => 30,                         // Espadafuria de Guinsoo
        [3748] = s => 0.0075 * s.Health,          // Hidra Titánica
        [3504] = _ => 20,                         // Pebetero Ardiente
    };
    // Quemaduras que provoca cualquier habilidad: Liandry y Fuegoscuro (la de Maldad es solo de la definitiva).
    static readonly Dictionary<int, Func<Stats, double>> Burns = new()
    {
        [6653] = _ => 0.06 * TargetHealth, [2503] = s => 60 + 0.06 * s.Ap,
    };
    // Daño propio del objeto en una pelea (lo que multiplican Forjado por el Maestro y Vulnerabilidad). Las quemaduras van aparte.
    static readonly Dictionary<int, double> OwnDamage = new()
    {
        [6655] = 150, [4646] = 150, [3118] = 90, [3152] = 100, [4645] = 60, [3153] = 126, [3091] = 45, [3115] = 40, [3124] = 30, [3302] = 40, [6672] = 65, [3100] = 120,
        [3078] = 180, [3508] = 120, [6662] = 130, [2510] = 100, [3748] = 60, [6698] = 80, [3074] = 60, [6631] = 60, [6699] = 90, [3068] = 90, [6664] = 90,
    };
    static readonly HashSet<int> SpellbladeItems = [3078, 3100, 3508, 6662, 2510];
    const int Rabadon = 3089;

    /// <summary>El daño de cada aumento con unas estadísticas (en unidades propias: solo se comparan entre sí).</summary>
    static readonly Dictionary<int, Func<Stats, double>> Formulas = new()
    {
        // Con números propios: base + proporciones.
        [3086] = s => 140 + 1.5 * s.Ad + 0.7 * s.Ap + 1.6 * s.OnHit + 0.5 * s.Burn,           // ¡¡¡ABEJAS!!! (área persistente: alarga la quemadura)
        [1006] = s => 900 + 0.6 * s.Ad + 0.36 * s.Ap + 4 * s.OnHit,                           // Vals de Espadas
        [1027] = s => 250 + 1.25 * s.Ad + 0.6 * s.Ap,                                         // Earthwake
        [1187] = s => 240 + 0.7 * (BaseAd + s.Ad) + 0.6 * s.Ap,                               // Flashbang
        [1310] = s => 135 + 2 * s.Ad + 0.9 * s.Ap,                                            // Clown College
        [1323] = s => 150 + 0.4 * s.Ap + 0.04 * s.Health,                                     // Cruelty
        [1329] = s => 350 + s.Ad + 0.6 * s.Ap,                                                // Biggest Snowball Ever
        [1335] = s => 150 + 0.4 * s.Ad + 0.2 * s.Ap,                                          // Goldrend
        [1415] = s => (1 + Math.Min(100, s.Crit + 25) / 33.3) * (30 + 0.07 * s.Ad + 0.07 * s.Ap), // Twin Fire
        [2005] = s => 40 + 0.4 * (BaseAd + s.Ad) + 0.25 * s.Ap,                               // Triggered Inferno
        [2091] = s => 400 + 0.6 * (BaseAd + s.Ad) + 0.4 * s.Ap,                               // Endless Decimation
        [2102] = s => s.Health,                                                               // Pressure Cooker
        [2139] = s => 200 + 1.25 * (s.Armor + 60) + 1.25 * (s.Mr + 20),                       // Porcupine
        [3039] = s => 500 + 1.25 * s.Ad + 0.75 * s.Ap,                                        // Salvation
        [3150] = s => 0.1 + 0.02 * s.Ap / 100,                                                // Upgrade Stormsurge
        [3163] = s => 550 + 0.55 * s.Ap + 0.055 * s.BonusHealth + 16.5 * s.HealPower,         // Enchanting Butterflies
        [3262] = s => 80 + (0.08 + 0.015 * (s.Ad + s.Ap) / 100) * TargetHealth,               // Slime Time
        [2004] = s => 300 + 7.5 * s.HealPower,                                                // Empowered By The Faithful
        [2133] = s => 3 + 0.2 * s.HealPower,                                                  // Mercy's Strike
        // Se lanzan con tus habilidades: también cuenta la aceleración.
        [1045] = s => s.Casts * (60 + 0.14 * s.Ad + 0.06 * s.Ap),                             // Infernal Conduit
        [1072] = s => s.Casts, [1076] = s => s.Casts, [1133] = s => s.Casts, [1390] = s => s.Casts, // Searing Dawn, Sonic Boom, Magic Missile, Phenomenal Evil
        [2077] = s => s.Casts * (90 + 0.1 * s.Ap + 0.005 * s.Health),                         // Ravenous Bind
        [2103] = s => s.Casts * (200 + 0.5 * s.Ad + 0.2 * s.Ap),                              // From Downtown
        [2129] = s => s.Casts * (180 + 0.2 * s.Ap),                                           // Terrain'd
        [3036] = s => s.Casts * s.Mana,                                                       // Double Time
        [3048] = s => s.Casts * (BaseAd + s.Ad) * s.CritFactor(),                             // Bouncing Bees
        [3049] = s => s.Casts * (125 + 2.2 * s.Armor),                                        // Armored Impact
        [3060] = s => 1 + 0.0075 * s.Haste,                                                   // One Hit Wonder
        [3078] = s => s.Casts * (130 + 0.3 * s.Ad + 0.19 * s.Ap),                             // The Boom and the Bass
        [3088] = s => s.Casts * (250 + 0.7 * s.Ad + 0.35 * s.Ap),                             // CRIMSON COBALT
        [3129] = s => s.Casts * (300 + 0.05 * s.BonusHealth),                                 // Sap Magic
        // Se lanzan con tus ataques: también cuenta la velocidad de ataque.
        [1036] = s => Math.Pow(s.Attacks, 1.5),                                               // Firebrand (se acumula)
        [1051] = s => s.Attacks * (40 + s.OnHit),                                             // Light 'Em Up!
        [1087] = s => s.Attacks * (0.3 * (BaseAd + s.Ad) + s.OnHit),                          // Typhoon
        [1129] = s => s.Attacks * (0.75 * s.Ap + 40),                                         // Marksmage
        [1181] = s => s.Attacks * 0.035 * s.Health,                                           // Heavy Hitter
        [1225] = s => s.Attacks * 0.4 * ((BaseAd + s.Ad) * s.CritFactor() + s.OnHit),         // Dual Wield
        [2016] = s => s.Attacks * 0.063 * s.Mana * (1 + s.Crit / 100 * 0.3),                  // Juiced
        [2135] = s => s.Attacks, [3016] = s => s.Attacks,                                     // Pin Cushion, Third Times the Harm
        [3052] = s => s.Attacks * (20 + 0.15 * s.Ad + 0.2 * s.Ap),                            // Hands off the Talent
        [3058] = s => 0.65 * (1 + (s.As + 1.75 * s.Ad) / 100) * (50 + s.OnHit),               // Tickle Monster
        [3116] = s => s.Attacks * (40 + 0.45 * s.Ad + 0.2 * s.Ap),                            // Take'em Down Down Down
        [1054] = s => s.Attacks + 0.65 * s.Casts,                                             // Master of Duality
        [1134] = s => s.Attack,                                                               // Draw Your Sword
        [3018] = s => (0.65 * (1 + 0.25 * s.As / 100)) * (BaseAd + 40 + 1.25 * s.Ad) * (1 + Math.Min(100, s.Crit) / 100 * (0.8 + (s.CritDamage + 0.5 * s.As) / 100)), // Big Shot
        // Críticos de habilidades, de objetos y de la definitiva.
        [1048] = s => (1 + Math.Min(100, s.Crit + 25 + 0.045 * s.Ap) / 100 * (0.45 + s.CritDamage / 100)) * (300 + (s.Magic ? s.Ap : 1.1 * s.Ad)), // Jeweled Gauntlet
        [1092] = s => s.CritFactor(25) * (60 + s.ItemDamage + s.Burn),                        // Vulnerability
        [3123] = s => s.CritFactor(25) * (300 + (s.Magic ? s.Ap : 1.1 * s.Ad)),               // Jeweled Bracelet
        [2127] = s => 200 + s.ItemDamage + s.Burn,                                            // Forged By The Master
        [1996] = s => 1 + 3 * Math.Min(1, s.Spellblades),                                     // Upgrade Sheen
        // Cambian o suben una estadística: la que más tengas.
        [1007] = s => BaseAd + s.Ad, [1205] = s => 60 + s.Ap + s.Ad / 0.6, [1206] = s => BaseAd + s.Ad + s.Ap / 1.66, // Blunt Force, ADAPt, escAPADe
        [1026] = s => 1 + 0.003 * s.Move,                                                     // Don't Blink
        [1311] = s => s.Ability * (1.1 + 0.005 * s.Mana / 100),                               // Overflow
        // Multiplican el daño de tus habilidades o todo tu daño: lo mejor es lo que más sube el tuyo.
        [1004] = Abilities, [1104] = Abilities, [1113] = Abilities, [1214] = Abilities, [2054] = Abilities, [2055] = Abilities, [2072] = Abilities,
        [2073] = Abilities, [2116] = Abilities, [2136] = Abilities, [3075] = Abilities, [3159] = Abilities,
        [1028] = Everything, [1195] = Everything, [1211] = Everything, [1325] = Everything, [2083] = Everything, [2111] = Everything, [2134] = Everything, [3132] = Everything,
    };
    static double Abilities(Stats s) => s.Ability;
    static double Everything(Stats s) => s.Own;

    /// <summary>¿Solo multiplica el daño que ya haces? (Lo mejor para él es lo mejor para ti: no pide nada especial.)</summary>
    public static bool IsGeneric(int augmentId) => Formulas.TryGetValue(augmentId, out var f) && (f == Abilities || f == Everything);

    public static bool Has(int augmentId) => Formulas.ContainsKey(augmentId);
    public static IEnumerable<int> Known => Formulas.Keys;

    public static Stats From(IEnumerable<ItemInfo> items, bool magic, double abilityShare)
    {
        var s = new Stats { Magic = magic, AbilityShare = Math.Clamp(abilityShare, 0, 1) };
        var list = items.ToList();
        foreach (var i in list)
        {
            double V(string key) => i.Stats?.GetValueOrDefault(key) ?? 0;
            s.Ad += V("ad"); s.Ap += V("ap"); s.As += V("as"); s.Haste += V("haste"); s.BonusHealth += V("health"); s.Armor += V("armor"); s.Mr += V("mr");
            s.Crit += V("crit"); s.CritDamage += V("critdmg"); s.Mana += V("mana"); s.Move += V("move"); s.HealPower += V("healpower");
            s.Lethality += V("lethality"); s.ArmorPen += V("armorpen"); s.FlatMagicPen += V("magicpenflat"); s.MagicPen += V("magicpen");
        }
        if (list.Any(i => i.Id == Rabadon)) s.Ap *= 1.3;
        foreach (var i in list)
        {
            if (OnHits.TryGetValue(i.Id, out var hit)) s.OnHit += hit(s);
            if (Burns.TryGetValue(i.Id, out var burn)) s.Burn += burn(s);
            s.ItemDamage += OwnDamage.GetValueOrDefault(i.Id);
            if (SpellbladeItems.Contains(i.Id)) s.Spellblades++;
        }
        return s;
    }

    /// <summary>Cuánto sube el daño del aumento si añades el objeto a los que llevas (0,5 = un 50 % más), o null si no se sabe calcular.</summary>
    public static double? Gain(int augmentId, ItemInfo item, IReadOnlyList<ItemInfo> mine, bool magic, double abilityShare)
    {
        if (!Formulas.TryGetValue(augmentId, out var damage)) return null;
        double before = damage(From(mine, magic, abilityShare));
        return before <= 0 ? null : damage(From(mine.Append(item), magic, abilityShare)) / before - 1;
    }
}
