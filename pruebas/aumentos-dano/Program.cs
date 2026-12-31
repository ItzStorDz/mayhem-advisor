// Con qué objetos hace más daño cada aumento de daño (src/Core/AugmentDamage.cs), con los 173 campeones: que salgan
// objetos, que sean de los que compra ese campeón y que ningún aumento con fórmula se quede sin ellos. Avisa además de los
// aumentos con daño que escalan con algo («+ 70 % AP») y no tienen fórmula, y de las fórmulas cuyo aumento ya no existe:
// es lo que hay que mirar cuando sale un parche.
// Uso: MAYHEM_DATA_DIR=<copia de datos> dotnet run -c Release [campeón]
using System.Text.RegularExpressions;
using MayhemAdvisor.Core;

using var http = new HttpClient();
var catalog = await AugmentCatalog.LoadAsync(http);
var data = await GameData.LoadAsync(http);
var stats = StatsStore.Load(Path.Combine(Paths.DataDir, "no-existe.jsonl"), data);
var builds = MayhemBuilds.Load(DataFiles.Resolve("mayhem-champion-builds.json"));
var table = MayhemAugments.Load(DataFiles.Resolve("mayhem-augments.json"));
catalog = catalog.WithExtraDescriptions(table.Descriptions);
stats.Global = builds;
stats.AugmentTable = table;
stats.Aramhex = ExternalAugments.Load(DataFiles.Resolve("aramhex-augments.json"));
stats.Aramkit = ExternalAugments.Load(DataFiles.Resolve("aramkit-augments.json"));
stats.AramkitBuilds = AugmentBuilds.Load(DataFiles.Resolve("aramkit-builds.json"));
stats.Links = new AugmentItemLinks(catalog.Augments, data, builds.ItemNames);
stats.Kits = ChampionKits.Load(DataFiles.Resolve("campeones-kit.json"));
var advisor = new Advisor(stats);
int bad = 0;
void Fail(string what) { bad++; Console.WriteLine("FALLO  " + what); }
var known = AugmentDamage.Known.Select(catalog.Get).OfType<Augment>().ToList();
foreach (var id in AugmentDamage.Known.Where(id => catalog.Get(id) is null)) Fail($"fórmula del aumento {id}, que no está en los datos");
int noStats = data.Items.Values.Count(i => i.IsFinal && i.InStore && i.Stats is null);
Console.WriteLine($"{known.Count} aumentos con fórmula; objetos finales de la tienda sin números: {noStats}");
if (data.Item(3115)?.Stats is not { } nashor || nashor.GetValueOrDefault("ap") < 50 || nashor.GetValueOrDefault("as") < 20) Fail("el Diente de Nashor no trae sus números");

foreach (var a in catalog.Augments.Where(a => !a.IsAnvil && !AugmentDamage.Has(a.Id) && table.Descriptions.ContainsKey(a.Id)))
    if (Regex.Matches(a.ExtraDescription, @"\d%\s*(bonus\s+)?(AD|AP)\b|of your maximum health|bonus armor \)").Count > 0 && Regex.IsMatch(a.ExtraDescription, @"deal|damage", RegexOptions.IgnoreCase))
        Console.WriteLine($"  sin fórmula, ¿hace falta? {a.Id} {a.Names.GetValueOrDefault("default")}: {Regex.Replace(a.ExtraDescription, @"\s+", " ")[..Math.Min(170, Regex.Replace(a.ExtraDescription, @"\s+", " ").Length)]}");

var champs = data.Champions.Keys.OrderBy(c => c).Where(c => stats.AramkitBuilds.Styles(c).Count > 0).ToList();
int empty = 0, total = 0, rare = 0; var emptyBy = new Dictionary<string, int>(); var first = new Dictionary<string, Dictionary<string, int>>();
foreach (var champ in champs)
    foreach (var a in known)
    {
        total++;
        var list = advisor.DamageItemsFor(a, champ, []);
        var name = a.Names.GetValueOrDefault("default") ?? a.Name;
        if (list.Count == 0) { empty++; emptyBy[name] = emptyBy.GetValueOrDefault(name) + 1; continue; }
        if (list.Any(x => double.IsNaN(x.Gain) || double.IsInfinity(x.Gain) || x.Gain <= 0)) Fail($"{champ} + {name}: cuenta rara");
        if (list.Any(x => !x.Item.Item.InStore || x.Item.Item.IsBoots || stats.Links.IsReward(x.Item.Item.Id))) Fail($"{champ} + {name}: objeto que no se compra");
        if (advisor.ItemsForAugment(a, champ, []).Count == 0) rare++;
        var f = first.TryGetValue(name, out var d) ? d : first[name] = [];
        f[list[0].Item.Item.NameEn!] = f.GetValueOrDefault(list[0].Item.Item.NameEn!) + 1;
    }
Console.WriteLine($"{champs.Count} campeones × {known.Count} aumentos: {total} casos, sin ningún objeto que lo aproveche {empty} ({(double)empty / total:P1}), cartas vacías {rare} (también antes)");

Console.WriteLine("  sin objetos, sobre todo: " + string.Join(", ", emptyBy.OrderByDescending(e => e.Value).Take(8).Select(e => $"{e.Key} {e.Value}")));
foreach (var (name, d) in first) Console.WriteLine($"  {name,-24} {string.Join(" · ", d.OrderByDescending(e => e.Value).Take(5).Select(e => $"{e.Key} {e.Value}"))}");

// El botón «Poner X en mi build»: nunca quita armadura o resistencia mágica para poner algo que no protege.
int buttons = 0, shown = 0;
foreach (var champ in champs)
    foreach (var a in known)
    {
        if (advisor.Build(champ, [], [("Brand", []), ("Lux", []), ("Garen", []), ("Jinx", []), ("Ahri", [])], [a], 3000).DamageTips is not { Count: > 0 } tips) continue;
        shown++;
        foreach (var t in tips.Where(t => t.Replace is not null))
        {
            buttons++;
            bool Protects(ItemInfo i) => i.Has("Armor") || i.Has("SpellBlock");
            if (Protects(t.Replace!) && !Protects(t.Items[0].Item)) Fail($"{champ} + {a.Name}: quita {t.Replace!.DisplayName} por {t.Items[0].Item.DisplayName}");
        }
    }
Console.WriteLine($"apartado en «Adaptar»: sale en {shown} casos, con botón en {buttons}");

foreach (var champ in args.Length > 0 ? args : ["Brand", "Ezreal", "Malphite", "Kayle"])
{
    Console.WriteLine($"\n== {data.ChampionName(champ)}");
    foreach (var a in known) Console.WriteLine($"   {a.Names.GetValueOrDefault("default"),-24} {string.Join(" · ", advisor.DamageItemsFor(a, champ, []).Select(x => $"{x.Item.Item.DisplayName} +{x.Gain:P0}"))}");
}
Console.WriteLine(bad == 0 ? "\nTODO BIEN" : $"\n{bad} FALLOS");
return bad;
