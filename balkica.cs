using System.Globalization;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

var outputFile = Environment.GetEnvironmentVariable("OUTPUT_FILE") ?? "nernur.txt";

var useTrGroupsEnv = (Environment.GetEnvironmentVariable("USE_TR_GROUPS") ?? "false").ToLowerInvariant();
var useTrGroups = useTrGroupsEnv is "1" or "true" or "yes";

var initialCursors = Enumerable.Range(0, 150).Select(i => i * 100).ToList();

var countries = new Dictionary<int, (string Eng, string Tr)>
{
    [1] = ("Turkey", "Türkiye"),
    [2] = ("Germany", "Almanya"),
    [3] = ("France", "Fransa"),
    [4] = ("France Sport", "Fransa Sport"),
    [5] = ("Spain", "İspanya"),
    [6] = ("Italy", "İtalya"),
    [7] = ("Netherlands", "Hollanda"),
    [8] = ("United Kingdom", "Birleşik Krallık"),
    [9] = ("Portugal", "Portekiz"),
    [10] = ("Russia", "Rusya"),
    [11] = ("Poland", "Polonya"),
    [12] = ("Romania", "Romanya"),
    [13] = ("Balkans", "Balkanlar"),
    [14] = ("Albania", "Arnavutluk"),
    [15] = ("Bulgaria", "Bulgaristan"),
    [16] = ("Arabia", "Arabistan"),
};

var categoryPriority = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase)
{
    ["TR Spor"] = 1,
    ["TR Ulusal"] = 2,
    ["TR Film"] = 3,
    ["TR Haber"] = 4,
    ["TR Yaşam"] = 5,
    ["TR Yerel"] = 6,
    ["TR Radyo"] = 7,
    ["TR Müzik"] = 8,
    ["TR Belgesel"] = 9,
    ["TR Çocuk"] = 10,
    ["TR Dini"] = 11,
    ["TR Diğer"] = 12,
};

var handler = new HttpClientHandler
{
    ServerCertificateCustomValidationCallback = HttpClientHandler.DangerousAcceptAnyServerCertificateValidator
};

using var httpClient = new HttpClient(handler)
{
    Timeout = TimeSpan.FromSeconds(15)
};
httpClient.DefaultRequestHeaders.TryAddWithoutValidation("Accept", "application/json");
httpClient.DefaultRequestHeaders.TryAddWithoutValidation("Referer", "https://geil.to/");
httpClient.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent", "AirTV-STB/1.0.0");

var allChannels = new List<(int CountryOrder, ChannelRecord Channel)>();

foreach (var kvp in countries)
{
    var countryOrder = kvp.Key;
    var (engName, trName) = kvp.Value;

    var groupChannels = await PlaylistService.FetchGroupAsync(
        httpClient,
        engName,
        trName,
        useTrGroups,
        initialCursors
    );

    Console.WriteLine($"{trName} ({engName}): {groupChannels.Count} kanal kaydı oluşturuldu.");

    foreach (var ch in groupChannels)
    {
        allChannels.Add((countryOrder, ch));
    }
}

var sortedChannels = allChannels
    .OrderBy(item => PlaylistService.GetSortKey(item.Channel, item.CountryOrder, categoryPriority).Priority)
    .ThenBy(item => PlaylistService.GetSortKey(item.Channel, item.CountryOrder, categoryPriority).Group, StringComparer.OrdinalIgnoreCase)
    .ThenBy(item => PlaylistService.GetSortKey(item.Channel, item.CountryOrder, categoryPriority).Name, StringComparer.OrdinalIgnoreCase)
    .Select(item => item.Channel)
    .ToList();

var m3uContent = PlaylistService.BuildM3uContent(sortedChannels);

var outDir = Path.GetDirectoryName(outputFile);
if (!string.IsNullOrWhiteSpace(outDir) && outDir != ".")
{
    Directory.CreateDirectory(outDir);
}

await File.WriteAllTextAsync(outputFile, m3uContent, new UTF8Encoding(false));

var groupOrderMap = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
foreach (var item in allChannels)
{
    var grp = item.Channel.Group;
    if (!groupOrderMap.ContainsKey(grp))
    {
        groupOrderMap[grp] = PlaylistService.GetSortKey(item.Channel, item.CountryOrder, categoryPriority).Priority;
    }
}

PlaylistService.PrintGroupSummary(sortedChannels, groupOrderMap);
Console.WriteLine($"Başarılı! {allChannels.Count} kanal işlendi ve '{outputFile}' dosyasına kaydedildi.");

internal sealed record ChannelRecord(string Id, string Name, string Group, string TvgId);

internal sealed class ChannelItem
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public string TvgId { get; set; } = "";
}

internal static class PlaylistService
{
    private const RegexOptions Ci = RegexOptions.IgnoreCase | RegexOptions.Compiled;

    private static readonly Regex SportRegex = new(
        @"BEIN SPO[RT]{0,3}S?|BEIN\s*1|S[- ]?SPORTS?|\bS SPORT\b|SPOR SMART|" +
        @"EUROSPORT|\bNBA\b|TJK TV|TIVIBU ?SPOR|TIVIBUSPOR|TRT SPOR|TABII SPOR|" +
        @"EXXEN SPO[RT]?|\bHT SPOR\b|EKOL SPOR|SPORTS TV|IDMAN TV|GALATASARAY TV|" +
        @"\bFB TV\b|\bGS TV\b|SARAN SPORT|SMART SPOR|SPOR|SPORT",
        Ci
    );

    private static readonly (string Category, Regex Pattern)[] CategoryRules =
    [
        ("TR Spor", SportRegex),
        ("TR Radyo", new Regex(@"\b(RADIO|RADYO)\b|\b(FM|MBAT FM|EFKAR FM|FMTV|F ?M)\b(?!\s*TV)|POWERTURK|POWER FM|SHOW RADYO|ALEM (?:FM|RADYO)|BABA RADYO|KRAL POP RADYO|PAL STATION|X NOSTALJI|RADIO ROCK|STANBUL FM", Ci)),
        ("TR Çocuk", new Regex(@"CARTOON|BOOMERANG|DISNEY|NICK(?:ELODEON|TOONS|JR|JUNIOR|\b)|BABY ?TV|BABYTV|MINIKA|MINICA|POKEMON|ANIMATION|ANIMASYON|TRT ?COCUK|COCUK HD|\bCOCUK\b|ANKA|BEN ?10|ANGRY BIRDS|CAILLOU|PEPPA|PEPE|HEIDI|SIRINLER|TOM & JERRY|SUNGER|SUNGER\s*BOB|SPIDERMAN|BARBIE|PIJAMA|PIRIL|RAFADAN|KELOGLAN|KUKULI|KUKILI|KOSTEBEK|CHICKY|BOOBA|WAKFU|GABBY|TAYO|NILOYA|PISI|LEYLEK|MASAL|CANIM KARDESIM|ADIBESA|MOMO|ALVIN|VIKINGLER|TRANSFORMERS|TROL AVCILARI|SMART\s*COCUK|COCUK\s*SMART|ILAHI COCUK|CILGIN ORMAN|KRAL SAKIR|SERCE KUS|ITFAYECI SAM|MUFFETIS|MAYMUNLAR|ELIF VE|ELIFIN|MIMOCAN|HAPSUU|RUYA TRENI|MASA KOCAAYI|PAK PIRPIR|LIMON ZEYTIN|GONCA TV|NASREDDIN|SEKER HOCA|SEVIMLI DOSTLAR|PAW PETROL|OSCAR COLLERDE|SL NILOYA|CBEEBIES|DUCK TV|JIM ?JAM|ENGLISH CLUB TV|EBA TV|TAVSAN|PATRON BEBEK|DIYARI|BAHA\b|SEF ROKKA|BULMACA KULESI|AKILLI TAVSAN|AKLILI|DA VINC KIDS|DA VINCI KIDS|DINAMIK ANIMASYON|BEST ANIMASYON|YILDIZ KIZ|KONUSAN TOM|JURASSIC WORLD|MONTAG|64\s*KARE", Ci)),
        ("TR Belgesel", new Regex(@"DISCOVERY|NATIONAL GEOGRAPHIC|NAT ?GEO|\bHISTORY\b|ANIMAL PLANET|DA VINCI(?! KIDS)|VIASAT|BBC EARTH|LOVE NATURE|TRT BELGESEL|EPIC DRAMA|TARIH TV|TARIM TV|TGRT BELGESEL|INVESTIGATION|DMAX|DOCUBOX|DOCU SCREEN|SCIENCE|\bIZ TV\b|YABAN|OUTDOOR|CHASSE|ANIMAUX|AGRO TV|CIFTCI TV|REDBULL TV|\bTLC\b", Ci)),
        ("TR Yaşam", new Regex(@"24 KITCHEN|GURME|BEIN GURME|LIFESTYLE|\bLIFE TV\b|FASHION|WM TV|EGE ILE GAGA|24 RAW|\bTVEM\b|\bTV EM\b|AUTOMOTO|LINE TV|BILGILENDIRME|WOMAN|TELEGRAM", Ci)),
        ("TR Haber", new Regex(@"(?:^|\b)24(?:\s*TV|\s*HABER)?(?:\b|$)|\bTV\s*24\b|HABER|\bNEWS\b|BLOOMBERG|\bCNN\b|EKOTURK|\bEKO ?TURK\b|\bEKOL\b|A ?PARA|APARA|PARANIN|HALK TV|TELE ?1|SOZCU|\bSZC\b|BENGU|BENGUTURK|TRT WORLD|TRT HABER|\bDHA\b|LIDER HABER|FLASH|FLASH HABER|MEDYA HABER|GLOBAL HABER|TRABZON HABER|BEIN SPORTS HABER|TURKHABER|HABERTURK|\bARTI TV\b|\bAKIT\b|TVNET|TV NET|MELTEM|A HABER|ULKE|A NEWS|KRT|ULUSAL", Ci)),
        ("TR Film", new Regex(@"CINEVERSE|CI\s*EVERSE|DREAM|DINAMIK\s*TURK|SINEMA|CINEMA|CINEMALAR|GLOBALLER|SINEMAX|SINEVIZYON|\bMOVIES?\b|MOVIEMAX|MOVIESMART|BEIN MOVIES|BEIN BOX|BOX OFFICE|\bFX\b|FX HD|YESILCAM|GLOBAL BOX|PROTURK|FIX CINEMA|KINGBOX|ARENA BOX|SHOWMAX|SHOW MAX|REAL BOX|SMART BOX|BEST (?:AKSIYON|BILIMKURGU|DRAM|HABABAM|IMBD|KOMEDI|KORKU|LOCA|NETFLIX|SALON|SAVAS|TURK|WESTERN|YESILCAM)|MAX|\bLOCA\b|\bSALON\b|\bVIZYON\b|AKSIYON|KOMEDI|\bKORKU\b|\bDRAM\b|WESTERN|BILIM ?KURGU|\bSAVAS\b|\bIMBD\b|\bIMDB\b|\bFILM\b|FILMBOX|HORROR|OSCAR|KEMAL SUNAL|KEMAL SUNA|\b007\b|\bCINE ?1\b|SIFIR TV|SON C BOOM|\bYERLI\b|SPIDERMAN(?! TV)|ARENA BOX|MOVIE SMART|\bMTURK TV\b|SERIES|\bDIZI\b|BEIN SERIES|DIZISMART", Ci)),
        ("TR Müzik", new Regex(@"TRT\s*MZK|TRT\s*MUZIK|90LAR|90\s*LAR|BARIS\s*MANCO|ROCK|TEMPO|RUMEL|POP|MUZIK|M\s*Z\s*K|POWER TURK|POWER ?TV|POWERTURK|POWER (?:DANCE|LOVE|HD)|\bPOWER\b|KRAL POP|KRAL ?TV|\bKRAL\b|NR ?1|NUMBER ?1|NUMBER ONE|DAMAR|ARABESK|AKUSTIK|AHMET KAYA|IBRAHIM ERKAL|IBRAHIM TATLISES|\bTATLISES\b|ZERRIN OZER|SEZEN AKSU|TARKAN|SELDA BAGCAN|CENGIZ KURTOGLU|MAHSUN KIRMIZIGUL|MUSLUM GURSES|YILDIZ TILBE|FERDI TAYFUR|\bFERDI\b|DURSUN AL|MTV LIVE|VINTAGE MUSIC|RETRO TURK|TURKCE POP|TURKCE KLASIK|SLOW KARADENIZ|\bSLOW\b|\bZARA\b|\bSONER ARICA\b|\bFM TV\b|\bFMTV\b|REDBOX", Ci)),
        ("TR Dini", new Regex(@"LALEGUL|DIYANET|MEHTAP|HILAL|KUDUS|SEMERKAND|MERCAN TV|VUSLAT|KARDELEN|DIYAR TV|\bDOST TV\b|\bYOL TV\b|HAYAT|HAYIRLI|HZ MERYEM|HZ OMER|HZ YUSUF|MAM EBU|ASHABI KEHF|HASAN VE HUSEYIN|SAT ?7 TURK|TRT DIYANET|\bTV ?5\b|\bTV5\b|REHBER|ILAHI|ILKE TV|MESAJ TV|SURELER|TURKCE MEAL|DURSUN AL ERZINCANLI|YUNUS EMRE|CEM TV|BARBAROS TV|ASLAN TV|TYT TURK|SATRANC|FASIL", Ci)),
        ("TR Ulusal", new Regex(@"\bTRT\b|\bTRT 1\b|\bTRT ?2\b|TRT2|\bTRT 3\b|TRT AVAZ|TRT TURK|TRT KURDI|TRT 4K|TRT EBA|\bKANAL D\b|\bATV\b|ATV AVRUPA|ATV EUROPA|STAR TV|\bSTAR\b|STAR HD|SHOW TV|SHOW TURK|\bSHOW\b|\bFOX\b|NOW ?TV|\bNOW\b|TV ?8|TV8[.,]5|BEYAZ TV|BEYAZ HD|\bBEYAZ\b|\b360\b|\bA2\b|TV ?100|TV ?4|TEVE ?2|TEVE2|CNN TURK|\bBRT ?[0-9]|\bBRTV\b|EURO ?D|EURO ?STAR|\bNTV\b|EXXEN TV|TIVITURK|TABII|OLAY TURK|KANAL AVRUPA|\bKANAL 7\b|KANAL 7 (?:AVRUPA|EUROPA)|EURO D|EURO STAR|SHOW TV EUROPA|TGRT EU|DUGUN TV|\bTBMM\b|\bTV 1\b|TVO TV|BEIN IZ", Ci)),
        ("TR Yerel", new Regex(@"TVDEN|TV DEN|ADANA|ADIYAMAN|AFYON|AKSARAY|ALANYA|ANAKKALE|\bANKARA\b|ANKA TV|ANKARA TURKIYEM|SANLIURFA|ANTALYA|\bBURSA\b|ELAZIG|ERCIS|ERZURUM|ESKISEHIR|\bES TV\b|\bER TV\b|ETV KAYSERI|ETV MANISA|GAZIANTEP|\bICEL\b|KAHRAMANMARAS|KAYSERI|KOCAELI|KON TV|KONYA|MALATYA|MERSIN|ORDU|ALTAS TV|SIVAS|TRABZON|TUNCELI|DERSIM|\bURFA\b|IZMIR TV|TON TV|KIBRIS|EDIRNE|DENIZLI|\bKAY TV\b|KENT TURK|HUNAT|\bOBB\b|KANAL 12|KANAL 15|KANAL 23|KANAL 24|KANAL 26|KANAL 3\b|KANAL 32|KANAL 33|KANAL 34|KANAL 360|KANAL 42|KANAL 58|KANAL 68|KANAL FIRAT|KANAL URFA|KANAL V\b|\bKANAL Z\b|KANAL T\b|KANAL HAYAT|GUNEYDOGU|\bEGE\b|TEK RUMELI|YENI KOCAELI|OLAY TV|\bGRT\b|SUN RTV|SUN TV|\bKOY TV\b|IZMIR|TIVI 6|TV 41|TV 42|TV 52|TV 264|KOZA TV|MC EU|MERCAN|KADIRGA|\bFANATIK\b|AS TV|ISVI|GURBET24|T.A.Y|TAY TV|\bTAY\b|\bTMB\b|AV TV|MAVI KARADENIZ|EGE ILE GAGA|GAZIANTEP GRT|VIYANA TV|LUYS|EDESSA|BIR TV|ANADOLU|DIYAR|ERTV|HRT|VIZYON 58|ADA TV|CAN TV|DEHA|SIFIR|EKIN TURK|AFROTURK|ARAS|ARKADAG|VATAN|DORU|AKSU TV|KARE TV|ON 4|ON 6|PAMUKKALE|UCANKUS|DENIZ POSTASI", Ci)),
    ];

    private static readonly (Regex Pattern, string Replacement)[] CategoryReplacements =
    [
        (new Regex(@"\bT RK\b", Ci), "TURK"),
        (new Regex(@"\bT RKIYEM\b", Ci), "TURKIYEM"),
        (new Regex(@"\bBENG\b", Ci), "BENGU"),
        (new Regex(@"\bBENGT\b", Ci), "BENGUT"),
        (new Regex(@"\bAK T\b", Ci), "AKIT"),
        (new Regex(@"\bS\s*NEMA\b", Ci), "SINEMA"),
        (new Regex(@"\bM N KA\b", Ci), "MINIKA"),
        (new Regex(@"\bOCUK\b", Ci), "COCUK"),
        (new Regex(@"\bM\s*Z\s*K\b", Ci), "MUZIK"),
        (new Regex(@"\bS ZC\b", Ci), "SOZCU"),
        (new Regex(@"\bSZC\b", Ci), "SOZCU"),
        (new Regex(@"\bLKE\b", Ci), "ULKE"),
        (new Regex(@"\bYE IL AM\b", Ci), "YESILCAM"),
        (new Regex(@"\bYE IL[ ]?CAM\b", Ci), "YESILCAM"),
        (new Regex(@"\bT[ÜU]RK\b", Ci), "TURK"),
        (new Regex(@"\bCI\s*EVERSE\b", Ci), "CINEVERSE"),
        (new Regex(@"\bBARIS\s*MANCO\b", Ci), "BARIS MANCO"),
        (new Regex(@"\bRUMEL\b", Ci), "RUMELI"),
        (new Regex(@"\bLALEGUL\b", Ci), "LALEGUL"),
    ];

    private static readonly Dictionary<char, char> CharMap = new()
    {
        ['Ç'] = 'C', ['ç'] = 'c',
        ['Ğ'] = 'G', ['ğ'] = 'g',
        ['İ'] = 'I', ['I'] = 'I', ['ı'] = 'i',
        ['Ö'] = 'O', ['ö'] = 'o',
        ['Ş'] = 'S', ['ş'] = 's',
        ['Ü'] = 'U', ['ü'] = 'u',
        ['Â'] = 'A', ['â'] = 'a',
        ['Î'] = 'I', ['î'] = 'i',
        ['Û'] = 'U', ['û'] = 'u',
    };

    public static string CleanChannelName(string name)
    {
        if (string.IsNullOrWhiteSpace(name))
            return "Bilinmeyen Kanal";

        var s = name;
        s = Regex.Replace(s, @"^\s*(?:4K\s*)?TR\s*:\s*", "", Ci);
        s = Regex.Replace(s, @"\s*\.[bcs]\b", "", Ci);
        s = Regex.Replace(s, @"\s+(?:4K|UHD|FHD|HD\+|HD|SD|HEVC|RAW|H265|H\.265|FEED)(?=\s|$)", "", Ci);
        s = Regex.Replace(s, @"S\s*[\x00-\x1F\x7F-\xFF?\s]*NEMA", "SINEMA", Ci);
        s = Regex.Replace(s, @"DREAM\s*T\s*R\s*K", "DREAM TURK", Ci);
        s = Regex.Replace(s, @"MINICA", "MINIKA", Ci);
        s = Regex.Replace(s, @"TRT\s*M\s*Z\s*K", "TRT MUZIK", Ci);
        s = Regex.Replace(s, @"\s+", " ");
        return s.Trim();
    }

    public static string NormalizeForCategory(string name)
    {
        var s = CleanChannelName(name);
        var sb = new StringBuilder(s.Length);
        foreach (var ch in s)
        {
            char mapped;
            sb.Append(CharMap.TryGetValue(ch, out mapped) ? mapped : ch);
        }
        s = sb.ToString();

        foreach (var (pattern, replacement) in CategoryReplacements)
        {
            s = pattern.Replace(s, replacement);
        }

        return s;
    }

    public static bool HasSportKeyword(string name) =>
        SportRegex.IsMatch(NormalizeForCategory(name));

    public static string CategorizeChannel(string name)
    {
        var s = NormalizeForCategory(name);
        if (Regex.IsMatch(s, @"KARADENIZ\s*BRT", Ci))
            return "TR Diğer";

        foreach (var (cat, pattern) in CategoryRules)
        {
            if (pattern.IsMatch(s))
                return cat;
        }

        return "TR Diğer";
    }

    public static (int Priority, string Group, string Name) GetSortKey(
        ChannelRecord ch,
        int countryOrder,
        Dictionary<string, int> categoryPriority)
    {
        var culture = CultureInfo.InvariantCulture;
        int p;
        if (categoryPriority.TryGetValue(ch.Group, out p))
            return (p, ch.Group.ToLower(culture), ch.Name.ToLower(culture));

        return (100 + countryOrder, ch.Group.ToLower(culture), ch.Name.ToLower(culture));
    }

    public static async Task<List<ChannelRecord>> FetchGroupAsync(
        HttpClient client,
        string engName,
        string trName,
        bool useTrGroupTitle,
        List<int> initialCursors)
    {
        var channels = new List<ChannelRecord>();
        var seenEntries = new HashSet<(string Id, string Group)>();
        var visitedCursors = new HashSet<int>();
        var cursorQueue = new List<int>(initialCursors);
        var idx = 0;
        var consecutiveEmpty = 0;

        while (idx < cursorQueue.Count)
        {
            var cursor = cursorQueue[idx++];
            if (!visitedCursors.Add(cursor))
                continue;

            var url = "https://geil.to/live/catalog/live/channels.json" +
                      $"?region=TR&language=tr&sort=name&filter[group]={Uri.EscapeDataString(engName)}&cursor={cursor}";

            try
            {
                using var response = await client.GetAsync(url);
                response.EnsureSuccessStatusCode();

                var items = new List<ChannelItem>();
                int? nextCursor = null;

                var root = await response.Content.ReadFromJsonAsync<JsonElement>();
                if (root.ValueKind == JsonValueKind.Array)
                {
                    foreach (var el in root.EnumerateArray())
                        items.Add(ParseItem(el));
                }
                else if (root.ValueKind == JsonValueKind.Object)
                {
                    JsonElement itemsProp;
                    if (root.TryGetProperty("items", out itemsProp) && itemsProp.ValueKind == JsonValueKind.Array)
                    {
                        foreach (var el in itemsProp.EnumerateArray())
                            items.Add(ParseItem(el));
                    }

                    JsonElement cursorProp;
                    int cursorVal;
                    if (root.TryGetProperty("next_cursor", out cursorProp) && cursorProp.TryGetInt32(out cursorVal))
                        nextCursor = cursorVal;
                    else if (root.TryGetProperty("cursor_next", out cursorProp) && cursorProp.TryGetInt32(out cursorVal))
                        nextCursor = cursorVal;
                }

                if (nextCursor.HasValue && nextCursor.Value > cursor && !visitedCursors.Contains(nextCursor.Value))
                    cursorQueue.Add(nextCursor.Value);

                if (items.Count == 0)
                {
                    consecutiveEmpty++;
                    if (consecutiveEmpty >= 3 && cursor > 1000)
                        break;
                    continue;
                }

                consecutiveEmpty = 0;
                var newAddedInPage = 0;

                foreach (var item in items)
                {
                    var chId = item.Id.Trim();
                    var rawName = item.Name.Trim();
                    var tvgId = item.TvgId.Trim();

                    if (string.IsNullOrEmpty(chId) || string.IsNullOrEmpty(rawName))
                        continue;

                    var cleanedName = CleanChannelName(rawName);
                    List<string> targetGroups;

                    if (engName == "Turkey")
                    {
                        var primaryGroup = CategorizeChannel(rawName);
                        targetGroups = [primaryGroup];
                        if (HasSportKeyword(rawName) && !targetGroups.Contains("TR Spor"))
                            targetGroups.Add("TR Spor");
                    }
                    else
                    {
                        targetGroups = [useTrGroupTitle ? trName : engName];
                    }

                    foreach (var groupLabel in targetGroups)
                    {
                        if (!seenEntries.Add((chId, groupLabel)))
                            continue;

                        channels.Add(new ChannelRecord(chId, cleanedName, groupLabel, tvgId));
                        newAddedInPage++;
                    }
                }

                if (items.Count >= 50 && newAddedInPage > 0)
                {
                    var nextGuess = cursor + items.Count;
                    if (!visitedCursors.Contains(nextGuess) && !cursorQueue.Contains(nextGuess))
                        cursorQueue.Add(nextGuess);
                }
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine($"[Uyarı] {engName} (cursor={cursor}) alınırken hata: {ex.Message}");
            }
        }

        return channels;
    }

    private static ChannelItem ParseItem(JsonElement el)
    {
        if (el.ValueKind != JsonValueKind.Object)
            return new ChannelItem();

        var id = "";
        JsonElement idProp;
        if (el.TryGetProperty("id", out idProp))
        {
            id = idProp.ValueKind == JsonValueKind.String
                ? (idProp.GetString() ?? "")
                : idProp.ToString();
        }

        var name = "";
        JsonElement nameProp;
        if (el.TryGetProperty("name", out nameProp) && nameProp.ValueKind == JsonValueKind.String)
            name = nameProp.GetString() ?? "";

        var tvgId = "";
        JsonElement tvgProp;
        if (el.TryGetProperty("tvg_id", out tvgProp) && tvgProp.ValueKind == JsonValueKind.String)
            tvgId = tvgProp.GetString() ?? "";

        return new ChannelItem { Id = id, Name = name, TvgId = tvgId };
    }

    public static string BuildM3uContent(IEnumerable<ChannelRecord> channels)
    {
        var sb = new StringBuilder();
        sb.AppendLine("#EXTM3U");

        foreach (var ch in channels)
        {
            var safeName = Regex.Replace(ch.Name, @"[\r\n]+", " ");
            sb.AppendLine($"#EXTINF:-1 tvg-id=\"{ch.TvgId}\" group-title=\"{ch.Group}\",{safeName}");
            sb.AppendLine($"http://vavoo.net/live2/play3/{ch.Id}.m3u8");
        }

        return sb.ToString();
    }

    public static void PrintGroupSummary(IEnumerable<ChannelRecord> channels, Dictionary<string, int> orderMap)
    {
        var counts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        foreach (var ch in channels)
        {
            counts[ch.Group] = counts.TryGetValue(ch.Group, out var c) ? c + 1 : 1;
        }

        Console.WriteLine("\nGrup / Kategori Dağılımı (Sıralı):");
        foreach (var kvp in counts.OrderBy(x => orderMap.TryGetValue(x.Key, out var o) ? o : 999)
                                   .ThenBy(x => x.Key, StringComparer.OrdinalIgnoreCase))
        {
            Console.WriteLine($"  - {kvp.Key}: {kvp.Value} kanal");
        }
    }
}
