using AutocadAsistan;
var b = BilgiBankasi.Yukle(); var m = new Motor(b);
if (args.Length > 0 && args[0] == "-k")
{
    var serit = b.Makrolar.Values.Where(x => x.Sekme != "").ToList();
    var yok = serit.Where(x => b.OgeBul(x.Kimlik, null, null, null) == null).ToList();
    Console.WriteLine($"Şerit düğmesi: {serit.Count - yok.Count}/{serit.Count} tanındı"); foreach (var y in yok) Console.WriteLine("  yok: " + y);
    var yok2 = serit.Where(x => b.OgeBul(null, x.Komut, x.Ad, null) == null).ToList();
    Console.WriteLine($"Makro kimliği olmadan: {serit.Count - yok2.Count}/{serit.Count}");
    foreach (var t in new[] { "Display drawing grid - On", "Snap mode - Off", "Infer Constraints - Off", "Dynamic Input - On", "Restrict cursor orthogonally - Off", "Restrict cursor to specified angles - On", "Isometric Drafting - Off", "Show snapping reference lines - On", "Snap cursor to 2D reference points - On", "Show/Hide Lineweight - Off", "Transparency - Off", "Selection Cycling - Off", "Snap cursor to 3D reference points - Off", "Snap UCS to active solids plane - Off", "Filters object selection - Off", "Show gizmos - Off", "Annotation Visibility: Show annotation objects - At all scales", "Add scales to annotative objects when the annotation scale changes - Off", "Annotation scale of the current view", "Workspace Switching", "Annotation Monitor - Off", "Drawing Units", "Quick Properties - Off", "Lock User Interface - Off", "Isolate Objects", "Graphics Performance", "Clean screen - Off", "Customization", "Model or Paper space" })
        Console.WriteLine($"  {(b.OgeBul(null, null, null, t) is { } k ? k.Baslik : "YOK !!!"),-40} ← {t}");
    return;
}
if (args.Length > 0 && args[0] == "-b") { Birim.Calis(b); await YeniSinama.Calis(b, m); return; }
if (args.Length > 0 && args[0] == "-z")
{
    // Yerel yapay zekâyı gerçek modelle dener: dotnet run -- -z ["soru"]
    var z = new YerelZeka(b); var modeller = await z.Modeller(); Console.WriteLine("modeller: " + string.Join(", ", modeller)); if (modeller.Count == 0) return;
    foreach (var q in args.Length > 1 ? args[1..] : new[] { "merdiven korkuluğu nasıl çizerim", "çizimdeki bütün kapıları tek seferde başka kapıyla değiştirmek", "iki dwg dosyasını karşılaştırmak", "yarın hava nasıl olacak" })
    {
        var kartlar = m.Ara(q, null, 5).Select(x => x.Kart).ToList(); var sw = System.Diagnostics.Stopwatch.StartNew(); long ilk = 0;
        try { var y = await z.Sor(q, kartlar, modeller[0], _ => { if (ilk == 0) ilk = sw.ElapsedMilliseconds; }); Console.WriteLine($"\n### {q}  ({ilk} ms ilk yazı, {sw.ElapsedMilliseconds} ms toplam)\nkartlar: {string.Join(", ", kartlar.Select(k => k.Anahtar))}\n{y.Metin}\nbilinen: {string.Join(", ", y.Kartlar.Select(k => k.Kod))}  şüpheli: {string.Join(", ", y.Supheli)}"); }
        catch (ZekaHatasi e) { Console.WriteLine($"\n### {q}\nHATA: {e.Message} {e.InnerException?.Message}"); }
    }
    return;
}
if (args.Length > 0 && args[0] == "-o")
{
    void G(string q) { var (r, y) = m.Anla(q); Console.WriteLine($"{q}\n    anlaşılan: {y.Metin}   düzeltme: {string.Join(", ", y.Duzeltmeler.Select(x => x.Yazilan + "→" + x.Anlasilan))}   bilinmeyen: {string.Join(", ", y.Bilinmeyen)}\n    {string.Join(" | ", r.Take(3).Select(x => $"{x.Kart.Baslik} {x.Puan:0.00}"))}"); }
    foreach (var q in new[] { "cizgyi ksmek istyorm", "lıne ı kesmk ıstıyorum hngi komt", "parelelcizgi cizmek", "çizgiyi hacamat etmek", "Düz çizgi çizemiyorum", "ofsetlemek", "zbartlamak istiyorum" }) G(q);
    m.Ogren("çizgiyi hacamat etmek", "TRIM"); m.Ogren("zbartlamak istiyorum", "FILLET");
    Console.WriteLine("--- öğrendikten sonra"); foreach (var q in new[] { "çizgiyi hacamat etmek", "şu çizgileri hacamat edeyim", "köşeyi zbartlamak", "zbrtlamak nasıl", "çizgiyi kopyalamak" }) G(q);
    return;
}
if (args.Length > 0 && args[0] == "-s")
{
    // Doğru yazılmış sık kelimelerden kaçı yanlışlıkla "düzeltiliyor"?
    var ks = File.ReadAllLines(args[1]); int yanlis = 0; var orn = new List<string>();
    foreach (var k in ks) { var y = m.Anla(k + " istiyorum").yorum; if (y.Duzeltmeler.Count > 0) { yanlis++; orn.Add($"{k}→{y.Duzeltmeler[0].Anlasilan}"); } }
    Console.WriteLine($"{yanlis}/{ks.Length} kelime gereksiz düzeltildi"); Console.WriteLine(string.Join("  ", orn.Take(int.Parse(args[2])))); return;
}
if (args.Length > 0 && args[0] == "-y") { Bozuk.Olc(b, m, args.Length > 1); return; }
if (args.Length > 0 && args[0] != "-v") { foreach (var r in m.Ara(string.Join(' ', args))) Console.WriteLine($"{r.Puan:0.00} {r.Kart.Baslik}"); return; }
foreach (var dosya in new[] { "sorular.txt", "sorular2.txt", "sorular3.txt", "sorular4.txt", "sorular5.txt" }) {
int ok = 0, top3 = 0, n = 0;
foreach (var s in File.ReadAllLines(Path.Combine(AppContext.BaseDirectory, "../../..", dosya)))
{
    if (s.Length == 0 || s[0] == ';') continue;
    var p = s.Split(" = ", 2); var bek = p[0].Split('|'); var soru = p[1]; string[]? sec = null;
    int at = soru.LastIndexOf(" @"); if (at > 0) { sec = new[] { soru[(at + 2)..] }; soru = soru[..at]; }
    var r = m.Ara(soru, sec); n++;
    bool Uyar(Kart k) => bek.Any(x => x == k.Kod || k.Kod == "" && k.Ad.StartsWith(x));
    bool d = bek[0] == "-" ? r.Count == 0 || r[0].Puan < Motor.IyiPuan : r.Count > 0 && Uyar(r[0].Kart);
    if (d) { ok++; top3++; } else if (r.Take(3).Any(x => Uyar(x.Kart))) top3++;
    if (!d || args.Length > 0) Console.WriteLine($"{(d ? "  " : "X ")}{soru}  [{p[0]}] → " + string.Join(", ", r.Take(4).Select(x => $"{(x.Kart.Kod == "" ? x.Kart.Ad : x.Kart.Kod)} {x.Puan:0.00}")));
}
Console.WriteLine($"ilk sırada {ok}/{n}, ilk üçte {top3}/{n}  ({dosya})");
}

static class Bozuk
{
    // Türkçe Q klavyede yan yana duran tuşlar
    static readonly string[] Satir = { "qwertyuıopğü", "asdfghjklşi", "zxcvbnmöç" };
    static char Yan(char c, Random r)
    {
        foreach (var s in Satir) { int i = s.IndexOf(c); if (i < 0) continue; int j = i + (r.Next(2) == 0 ? -1 : 1); return s[Math.Clamp(j == i ? i + 1 : j, 0, s.Length - 1)]; }
        return c;
    }
    static string Harf(string k, Random r)
    {
        if (k.Length < 4) return k;
        int i = r.Next(1, k.Length);
        return r.Next(4) switch
        {
            0 => k.Remove(i, 1),                                               // harf eksik
            1 => i + 1 < k.Length ? k[..i] + k[i + 1] + k[i] + k[(i + 2)..] : k.Remove(i, 1),   // yer değiştirmiş
            2 => k[..i] + Yan(char.ToLower(k[i]), r) + k[(i + 1)..],            // yan tuş
            _ => k[..i] + k[i] + k[i..],                                        // çift basılmış
        };
    }
    static readonly HashSet<string> Dolgu = "istiyorum nasıl hangi komutu kullanayım bu bir lazım yapmak".Split(' ').ToHashSet();
    static List<int> Icerik(string[] w) => Enumerable.Range(0, w.Length).Where(i => w[i].Length >= 4 && !Dolgu.Contains(w[i])).ToList();

    public static void Olc(BilgiBankasi b, Motor m, bool ayrinti)
    {
        var sorular = new List<(string[] bek, string soru)>();
        foreach (var d in new[] { "sorular.txt", "sorular2.txt", "sorular3.txt" })
            foreach (var s in File.ReadAllLines(Path.Combine(AppContext.BaseDirectory, "../../..", d)))
            {
                if (s.Length == 0 || s[0] is ';' or '-' || s.Contains(" @")) continue;
                var p = s.Split(" = ", 2); if (p[1].Length > 7) sorular.Add((p[0].Split('|'), p[1]));
            }
        var turler = new (string, Func<string, Random, string>)[]
        {
            ("temiz", (s, r) => s),
            ("bir kelimede bir harf hatası", (s, r) => { var w = s.Split(' '); var ic = Icerik(w); if (ic.Count > 0) { int i = ic[r.Next(ic.Count)]; w[i] = Harf(w[i], r); } return string.Join(' ', w); }),
            ("her kelimede bir harf hatası", (s, r) => string.Join(' ', s.Split(' ').Select(k => Harf(k, r)))),
            ("bir kelimede iki harf hatası", (s, r) => { var w = s.Split(' '); var ic = Icerik(w); if (ic.Count > 0) { int i = ic[r.Next(ic.Count)]; w[i] = Harf(Harf(w[i], r), r); } return string.Join(' ', w); }),
            ("iki kelime bitişik", (s, r) => { var w = s.Split(' ').ToList(); if (w.Count > 1) { int i = r.Next(w.Count - 1); w[i] += w[i + 1]; w.RemoveAt(i + 1); } return string.Join(' ', w); }),
            ("mesaj dili, sesli harf düşmüş", (s, r) => { var w = s.Split(' '); for (int i = 0; i < w.Length; i++) if (w[i].Length >= 5) { var ses = Enumerable.Range(1, w[i].Length - 2).Where(x => "aeıioöuü".Contains(w[i][x])).ToList(); if (ses.Count > 0) w[i] = w[i].Remove(ses[r.Next(ses.Count)], 1); } return string.Join(' ', w); }),
        };
        foreach (var (ad, boz) in turler)
        {
            // Bozuk sorular sırayla üretilir (hep aynı çıksın), aramalar çekirdeklerin yarısında birlikte yapılır
            var isler = new List<(string[] bek, string q, int tur)>();
            for (int t = 0; t < (ad == "temiz" ? 1 : 3); t++)
            {
                var r = new Random(1000 + t);
                foreach (var (bek, soru) in sorular) isler.Add((bek, boz(soru, r), t));
            }
            int n = isler.Count; var ilkmi = new bool[n]; var ucmu = new bool[n]; var not = new string?[n];
            Parallel.For(0, n, new ParallelOptions { MaxDegreeOfParallelism = Math.Max(1, Environment.ProcessorCount / 2) }, i =>
            {
                var (bek, q, t) = isler[i]; var c = m.Ara(q, null, 4);
                bool Uyar(Sonuc x) => bek.Any(y => y == x.Kart.Kod || x.Kart.Kod == "" && x.Kart.Ad.StartsWith(y));
                ilkmi[i] = c.Count > 0 && Uyar(c[0]); ucmu[i] = c.Take(3).Any(Uyar);
                if (ayrinti && t == 0 && !ucmu[i]) not[i] = $"   X {q}  [{bek[0]}] → {string.Join(", ", c.Take(2).Select(x => x.Kart.Baslik + " " + x.Puan.ToString("0.00")))}";
            });
            int ilk = ilkmi.Count(x => x), uc = ucmu.Count(x => x);
            foreach (var s in not) if (s != null) Console.WriteLine(s);
            Console.WriteLine($"{ad,-34} ilk sırada %{100.0 * ilk / n:0.0}  ilk üçte %{100.0 * uc / n:0.0}  ({n} soru)");
        }
    }
}
