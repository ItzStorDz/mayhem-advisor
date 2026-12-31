namespace MayhemAdvisor.Core;

/// <summary>
/// Qué se compra en CADA situación, aprendido de las partidas guardadas (las tuyas y las de la comunidad): parte de lo que
/// compra la gente con el campeón y lo ajusta por lo que ya llevas, tus aumentos y cuánto daño mágico hace el rival. Para cada
/// una de esas cosas mira cuánto MÁS (o menos) de lo normal se compra cada objeto y multiplica.
/// Antes la app elegía un «estilo de build» (tanque, AP, on-hit…) y repetía lo habitual de ese estilo.
/// Medido el 2026-12-30: aprende de 7.507 partidas y se examina con las 1.500 siguientes (14.800 jugadores, ninguno visto).
/// Parte de lo que compraron después que estaba en la build propuesta, con 0 / 1 / 2 / 3 objetos ya comprados: por estilos
/// 60,3 / 58,3 / 53,3 / 43,1 %; el modelo solo, 64,2 / 62,3 / 57,7 / 47,9 %; dentro de la app, 62,5 / 60,8 / 56,7 / 47,4 %. Con 1.500 partidas ya se consigue casi todo (y la app se
/// descarga hasta 6.000). Comprar lo que compra la gente no hace ganar más por sí solo: el % de victorias de cada objeto, las
/// resistencias y lo que piden tus aumentos se suman aparte (Advisor.Score).
/// </summary>
public sealed class BuyModel
{
    /// <summary>Menos partidas que estas no bastan para aprender (se sigue con los estilos de aramkit).</summary>
    public const int MinMatches = 800;
    /// <summary>Jugadores con el campeón (y 2+ objetos terminados) para fiarse.</summary>
    const int MinPlayers = 60;
    // Partidas «virtuales» con las que cada cifra se acerca a otra más general (con pocos datos manda la general).
    const double ChampionPrior = 8, PairPrior = 40, LiftPrior = 10, AugmentPrior = 25, MagicPrior = 40;
    /// <summary>Peso de los aumentos (1,2 fue lo mejor con partidas aparte del examen; con 0,6 acertaba 0,6 puntos menos).</summary>
    const double AugmentWeight = 1.2;
    const int MagicBins = 5;

    readonly Dictionary<string, int> _champ = new(StringComparer.OrdinalIgnoreCase);
    readonly Dictionary<int, int> _item = [], _aug = [];
    int[] _ids = [];
    float[] _players = [];          // [campeón]
    float[][] _bought = [];         // [campeón][objeto]
    float[] _all = [];              // [objeto], entre todos
    float _total;
    readonly Dictionary<int, float[]> _pair = [];     // campeón × objeto que ya lleva → [objeto]
    float[][] _pairAll = [], _pairExpected = [];      // objeto que ya lleva → [objeto]: comprados, y los que serían «lo normal»
    float[][] _augGot = [], _augExpected = [];
    float[][] _magicGot = [], _magicExpected = [];    // [tramo de daño mágico][objeto]

    public int Players => (int)_total;

    /// <summary>El objeto que se compra (el Báculo del Arcángel, no el Abrazo del Serafín en que se convierte).</summary>
    static int Bought(int id) => id switch { 3040 => 3003, 3042 => 3004, 3121 => 3119, _ => id };

    static bool Counts(GameData data, int id) => data.Item(id) is { IsFinal: true, InStore: true, IsBoots: false, PriceTotal: >= 2000 } i
                                                 && data.IsSold(i) && !i.Has("Consumable") && !i.Has("Trinket") && !i.Has("Lane");

    static int Bin(double magic) => magic < 0.30 ? 0 : magic < 0.42 ? 1 : magic < 0.54 ? 2 : magic < 0.66 ? 3 : 4;

    /// <param name="magicShare">Parte mágica del daño que suele hacer un campeón (0-1).</param>
    /// <returns>Null si hay pocas partidas.</returns>
    public static BuyModel? Train(IReadOnlyList<MatchRecord> records, GameData data, Func<string, double> magicShare)
    {
        if (records.Count < MinMatches) return null;
        var model = new BuyModel();
        var rows = new List<(int Champ, int[] Items, int[] Augs, int Bin)>(records.Count * 10);
        int Index<T>(Dictionary<T, int> d, T key) where T : notnull { if (!d.TryGetValue(key, out int i)) d[key] = i = d.Count; return i; }
        foreach (var r in records)
        {
            var share = r.Players.Select(p => magicShare(p.Champion)).ToArray();
            foreach (var p in r.Players)
            {
                var items = p.Items.Select(Bought).Where(id => Counts(data, id)).Distinct().ToArray();
                if (items.Length < 2) continue;
                double magic = 0; int foes = 0;
                for (int k = 0; k < r.Players.Count; k++) if (r.Players[k].Team != p.Team) { magic += share[k]; foes++; }
                rows.Add((Index(model._champ, p.Champion), items.Select(i => Index(model._item, i)).ToArray(),
                          p.Augments.Distinct().Select(a => Index(model._aug, a)).ToArray(), Bin(foes == 0 ? 0.5 : magic / foes)));
            }
        }
        if (rows.Count == 0) return null;

        int champs = model._champ.Count, items_ = model._item.Count;
        float[][] Table(int n) => Enumerable.Range(0, n).Select(_ => new float[items_]).ToArray();
        model._ids = model._item.OrderBy(kv => kv.Value).Select(kv => kv.Key).ToArray();
        model._players = new float[champs];
        model._bought = Table(champs);
        model._all = new float[items_];
        model._total = rows.Count;
        foreach (var row in rows)
        {
            model._players[row.Champ]++;
            foreach (int i in row.Items) { model._bought[row.Champ][i]++; model._all[i]++; }
        }

        // «Lo normal» de cada campeón: la suma de estas filas dice cuántas compras tocarían si diera igual lo que ya llevas,
        // tu aumento o el rival. Se suman por grupos de jugadores (campeón × objeto, campeón × aumento…), no uno a uno.
        var usual = Enumerable.Range(0, champs).Select(c => Enumerable.Range(0, items_).Select(i => (float)model.Usual(c, i)).ToArray()).ToArray();
        model._pairAll = Table(items_); model._pairExpected = Table(items_);
        model._augGot = Table(model._aug.Count); model._augExpected = Table(model._aug.Count);
        model._magicGot = Table(MagicBins); model._magicExpected = Table(MagicBins);
        var augHolders = new Dictionary<(int Aug, int Champ), int>();
        var binPlayers = new Dictionary<(int Bin, int Champ), int>();
        foreach (var (c, items, augs, bin) in rows)
        {
            foreach (int j in items)
            {
                if (!model._pair.TryGetValue(c * items_ + j, out var local)) model._pair[c * items_ + j] = local = new float[items_];
                foreach (int i in items) if (i != j) { local[i]++; model._pairAll[j][i]++; }
            }
            foreach (int a in augs)
            {
                augHolders[(a, c)] = augHolders.GetValueOrDefault((a, c)) + 1;
                foreach (int i in items) model._augGot[a][i]++;
            }
            binPlayers[(bin, c)] = binPlayers.GetValueOrDefault((bin, c)) + 1;
            foreach (int i in items) model._magicGot[bin][i]++;
        }
        static void AddUsual(float[] to, float[] row, float times) { for (int i = 0; i < to.Length; i++) to[i] += row[i] * times; }
        for (int c = 0; c < champs; c++)
            for (int j = 0; j < items_; j++)
                if (model._bought[c][j] > 0) AddUsual(model._pairExpected[j], usual[c], model._bought[c][j]);
        foreach (var ((a, c), n) in augHolders) AddUsual(model._augExpected[a], usual[c], n);
        foreach (var ((b, c), n) in binPlayers) AddUsual(model._magicExpected[b], usual[c], n);
        return model;
    }

    /// <summary>Parte de los jugadores del campeón que compra el objeto.</summary>
    double Usual(int champ, int item) =>
        (_bought[champ][item] + ChampionPrior * _all[item] / _total) / (_players[champ] + ChampionPrior);

    /// <summary>
    /// Con este campeón, lo que llevas, tus aumentos y el rival: lo que se compra cada objeto que aún no tienes (0-1, sumando
    /// los que faltan para 5). Null si no hay datos suficientes del campeón.
    /// </summary>
    /// <param name="enemyMagic">Parte mágica del daño enemigo (0-1).</param>
    public IReadOnlyDictionary<int, double>? Shares(string champion, IEnumerable<int> owned, IEnumerable<int> augments, double enemyMagic)
    {
        if (!_champ.TryGetValue(champion, out int c) || _players[c] < MinPlayers) return null;
        int width = _ids.Length, bin = Bin(enemyMagic);
        var mine = owned.Select(Bought).Distinct().Where(_item.ContainsKey).Select(id => _item[id]).ToArray();
        var augs = augments.Distinct().Where(_aug.ContainsKey).Select(id => _aug[id]).ToArray();
        double few = Math.Max(3, _players[c] * 0.01), sum = 0;
        var shares = new Dictionary<int, double>();
        for (int i = 0; i < width; i++)
        {
            if (_bought[c][i] < few || mine.Contains(i)) continue;
            double usual = Usual(c, i), log = Math.Log(usual);
            foreach (int j in mine)
            {
                double general = (_pairAll[j][i] + LiftPrior) / (_pairExpected[j][i] + LiftPrior);
                double together = (_pair.GetValueOrDefault(c * width + j)?[i] ?? 0) + PairPrior * Math.Min(0.95, usual * general);
                log += Math.Log(together / (_bought[c][j] + PairPrior) / usual);
            }
            foreach (int a in augs) log += AugmentWeight * Math.Log((_augGot[a][i] + AugmentPrior) / (_augExpected[a][i] + AugmentPrior));
            log += Math.Log((_magicGot[bin][i] + MagicPrior) / (_magicExpected[bin][i] + MagicPrior));
            double share = Math.Exp(log);
            shares[_ids[i]] = share;
            sum += share;
        }
        if (shares.Count == 0 || sum <= 0) return null;
        double scale = Math.Max(1, 5 - mine.Length) / sum;
        foreach (var id in shares.Keys.ToList()) shares[id] = Math.Min(0.97, shares[id] * scale);
        return shares;
    }
}
