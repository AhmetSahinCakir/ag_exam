using System.Globalization;
using System.IO.Compression;
using System.Net;
using System.Text;
using System.Text.Json;
using SinavAjan.Core;

namespace SinavAjan.Tests;

internal static class Program
{
    private static int _failed;
    private static int _passed;

    private static void Check(bool condition, string what)
    {
        if (condition)
        {
            _passed++;
        }
        else
        {
            _failed++;
            Console.WriteLine($"  BAŞARISIZ: {what}");
        }
    }

    private static void Equal<T>(T expected, T actual, string what) =>
        Check(EqualityComparer<T>.Default.Equals(expected, actual), $"{what}: beklenen {expected}, bulunan {actual}");

    private static async Task<int> Main(string[] args)
    {
        Console.OutputEncoding = Encoding.UTF8;
        PolicyTests();
        TurkishCultureTests();
        EnforcementTests();
        FfmpegTests();
        FfmpegProviderTests();
        DiscoveryParseTests();
        SubmissionRuleTests();
        ExamKindTests();
        StudentNumberTests();

        string? server = null;
        var discover = false;
        for (var i = 0; i < args.Length; i++)
        {
            if (args[i] is "server" or "--server" && i + 1 < args.Length) server = args[++i];
            if (args[i] is "discover" or "--discover") discover = true;
        }
        if (server != null || discover) await IntegrationAsync(server);

        Console.WriteLine($"{_passed} denetim geçti, {_failed} başarısız.");
        return _failed == 0 ? 0 : 1;
    }

    private static Policy MakePolicy(bool appWindowsOnly = true) => new(
        new PolicyDto
        {
            Version = "t1",
            Patterns =
            {
                @"C:\Program Files\Cisco Packet Tracer*\",
                @"C:\Program Files (x86)\Cisco Packet Tracer*\",
            },
            WindowsKill = { "notepad.exe", "mspaint.exe" },
            NeverKill = { @"C:\Program Files\NVIDIA Corporation\**" },
            AppWindowsOnly = appWindowsOnly,
        },
        @"C:\Windows",
        new[] { @"D:\Sinav\SinavAjan.exe", @"D:\Sinav\ffmpeg.exe", null });

    private static void PolicyTests()
    {
        Console.WriteLine("İzin listesi kuralları");
        var p = MakePolicy();
        Equal(PathClass.Allowed, p.Classify(@"C:\Program Files\Cisco Packet Tracer 8.2.2\bin\PacketTracer.exe"), "PT");
        Equal(PathClass.Allowed, p.Classify(@"C:\Program Files\Cisco Packet Tracer 8.2.2\bin\QtWebEngineProcess.exe"), "PT yardımcı süreç");
        Equal(PathClass.Allowed, p.Classify(@"c:\program files (x86)\cisco packet tracer 7.3\bin\PacketTracer7.exe"), "PT x86 küçük harf");
        Equal(PathClass.Allowed, p.Classify(@"C:\Program Files\Cisco Packet Tracer\bin\PacketTracer.exe"), "PT sürümsüz klasör");
        Equal(PathClass.Allowed, p.Classify(@"\\?\C:\Program Files\Cisco Packet Tracer 8.2.2\bin\PacketTracer.exe"), "PT \\\\?\\ öneki");
        Equal(PathClass.Forbidden, p.Classify(@"C:\Program Files\Cisco\Packet Tracer 8\bin\PacketTracer.exe"), "farklı klasör");
        Equal(PathClass.Forbidden, p.Classify(@"C:\Program Files\Google\Chrome\Application\chrome.exe"), "Chrome");
        Equal(PathClass.Forbidden, p.Classify(@"C:\Users\ali\AppData\Local\Discord\app-1.0\Discord.exe"), "Discord");
        Equal(PathClass.Forbidden, p.Classify(@"C:\Program Files\WindowsApps\Microsoft.WindowsNotepad_11.2312_x64__8wekyb3d8bbwe\Notepad\Notepad.exe"), "Win11 Not Defteri");
        Equal(PathClass.Windows, p.Classify(@"C:\Windows\explorer.exe"), "explorer");
        Equal(PathClass.Windows, p.Classify(@"C:\WINDOWS\System32\cmd.exe"), "cmd");
        Equal(PathClass.Windows, p.Classify(@"C:\Windows\SystemApps\Microsoft.Windows.StartMenuExperienceHost_cw5n1h2txyewy\StartMenuExperienceHost.exe"), "başlat menüsü");
        Equal(PathClass.Forbidden, p.Classify(@"C:\Windows\System32\notepad.exe"), "Win10 Not Defteri (istisna)");
        Equal(PathClass.Forbidden, p.Classify(@"C:\WINDOWS\system32\NOTEPAD.EXE"), "Not Defteri büyük harf");
        Equal(PathClass.Forbidden, p.Classify(@"C:\WindowsSahte\zararli.exe"), "C:\\Windows önek tuzağı");
        Equal(PathClass.NeverKill, p.Classify(@"C:\Program Files\NVIDIA Corporation\NVIDIA GeForce Experience\NVIDIA Share.exe"), "kapatma_disi");
        Equal(PathClass.Allowed, p.Classify(@"D:\Sinav\SinavAjan.exe"), "ajanın kendisi");
        Equal(PathClass.Allowed, p.Classify(@"d:\sinav\FFMPEG.EXE"), "ffmpeg");
        Equal(PathClass.Forbidden, p.Classify(@"D:\Sinav\baska.exe"), "ajan klasöründeki başka exe");
        Equal(PathClass.Unknown, p.Classify(null), "yol okunamadı");
        Equal("chrome.exe", Policy.FileName(@"C:\x\chrome.exe"), "dosya adı");
        Check(Policy.Compile(@"C:\A*\b?.exe").IsMatch(@"C:\Abc\b1.exe"), "glob * ve ?");
        Check(!Policy.Compile(@"C:\A*\b.exe").IsMatch(@"C:\Abc\x\b.exe"), "glob * klasör aşmaz");
        Check(Policy.Compile(@"C:\A\**\b.exe").IsMatch(@"C:\A\x\y\b.exe"), "glob ** klasör aşar");

        // Panelde "Ayarlar → İzin verilen programlar"a yazılan bir program adı: nereye kurulu
        // olursa olsun izinlidir; adı yalnızca benzeyen bir program izinli olmaz.
        var byName = Policy.Compile(@"**\putty.exe");
        Check(byName.IsMatch(@"C:\Program Files\PuTTY\putty.exe"), "adıyla izin: Program Files altında");
        Check(byName.IsMatch(@"D:\Araçlar\İndirilenler\PUTTY.EXE"), "adıyla izin: başka klasörde, büyük harfle");
        Check(!byName.IsMatch(@"C:\Program Files\PuTTY\notputty.exe"), "adıyla izin: adı benzeyen program izinli değil");
        Check(!byName.IsMatch(@"C:\putty.exe.indirilen\chrome.exe"), "adıyla izin: klasör adı program sayılmaz");
        var named = new Policy(new PolicyDto { Patterns = new List<string> { @"**\putty.exe" } }, @"C:\Windows",
            Array.Empty<string?>());
        Equal(PathClass.Allowed, named.Classify(@"C:\Windows\System32\putty.exe"), "adıyla izin: Windows klasöründe de izinli");
        Equal(PathClass.Forbidden, named.Classify(@"C:\Program Files\Google\Chrome\Application\chrome.exe"),
            "adıyla izin: listede olmayan program yasak");
    }

    private static void TurkishCultureTests()
    {
        Console.WriteLine("Türkçe kültürde büyük/küçük harf (I/İ/ı/i)");
        var previous = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("tr-TR");
            var p = MakePolicy();
            Equal(PathClass.Allowed, p.Classify(@"C:\PROGRAM FILES\CISCO PACKET TRACER 8.2.2\BIN\PACKETTRACER.EXE"), "tr-TR büyük harf PT");
            Equal(PathClass.Windows, p.Classify(@"C:\WINDOWS\EXPLORER.EXE"), "tr-TR WINDOWS");
            Equal(PathClass.Forbidden, p.Classify(@"C:\WINDOWS\SYSTEM32\MSPAINT.EXE"), "tr-TR MSPAINT (I harfi)");
        }
        catch (CultureNotFoundException)
        {
            Console.WriteLine("  (tr-TR kültürü bu sistemde yok; atlandı)");
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    private const string Pt = @"C:\Program Files\Cisco Packet Tracer 8.2.2\bin\PacketTracer.exe";
    private const string Chrome = @"C:\Program Files\Google\Chrome\Application\chrome.exe";
    private const string Explorer = @"C:\Windows\explorer.exe";
    private const string Overlay = @"C:\Program Files\Acme\overlay.exe";

    private static int CountEvents(EnforcementResult result, string type) => result.Events.Count(e => e.Type == type);

    private static void EnforcementTests()
    {
        Console.WriteLine("Denetim mantığı");
        var policy = MakePolicy();
        var logic = new EnforcementLogic(selfPid: 999);
        var ptWindow = new ProcWindow(100, Pt, "Cisco Packet Tracer", true);
        var ptFg = new ForegroundSnapshot(100, Pt, "Cisco Packet Tracer");
        TimeSpan T(double s) => TimeSpan.FromSeconds(s);

        // Chrome has a window -> killed; PT, Explorer and the agent itself are not.
        var r = logic.Evaluate(new DesktopSnapshot(ptFg, new[]
        {
            ptWindow,
            new ProcWindow(200, Chrome, "Yeni Sekme - Google Chrome", true),
            new ProcWindow(300, Explorer, "Program Manager", true),
            new ProcWindow(999, Chrome, "kendimiz", true),
            new ProcWindow(400, Overlay, "", false),
        }, 1), policy, 5, T(0));
        Equal(1, r.Kills.Count, "yalnızca Chrome kapatılır");
        Equal(200, r.Kills.FirstOrDefault()?.Pid ?? 0, "kapatılan pid");
        Equal(1, CountEvents(r, "foreground_change"), "ilk öndeki pencere kaydı");
        Equal(0, CountEvents(r, "monitor_change"), "tek monitör uyarı vermez");

        // Start menu (explorer) in front for 2 seconds, then back: no warning.
        var explorerFg = new ForegroundSnapshot(300, Explorer, "Başlat");
        r = logic.Evaluate(new DesktopSnapshot(explorerFg, new[] { ptWindow }, 1), policy, 5, T(1));
        Equal(0, CountEvents(r, "foreign_foreground"), "1 sn: uyarı yok");
        r = logic.Evaluate(new DesktopSnapshot(explorerFg, new[] { ptWindow }, 1), policy, 5, T(3));
        Equal(0, CountEvents(r, "foreign_foreground"), "2 sn: uyarı yok");
        r = logic.Evaluate(new DesktopSnapshot(ptFg, new[] { ptWindow }, 1), policy, 5, T(4));
        Equal(0, CountEvents(r, "foreground_restored"), "uyarı çıkmadıysa 'geri döndü' de yok");

        // Explorer in front for more than 5 seconds: one warning, not repeated every second.
        r = logic.Evaluate(new DesktopSnapshot(explorerFg, new[] { ptWindow }, 1), policy, 5, T(10));
        r = logic.Evaluate(new DesktopSnapshot(explorerFg, new[] { ptWindow }, 1), policy, 5, T(14.9));
        Equal(0, CountEvents(r, "foreign_foreground"), "4.9 sn: henüz uyarı yok");
        r = logic.Evaluate(new DesktopSnapshot(explorerFg, new[] { ptWindow }, 1), policy, 5, T(15.1));
        Equal(1, CountEvents(r, "foreign_foreground"), "5 sn aşıldı: uyarı");
        Equal("explorer.exe", r.Events.First(e => e.Type == "foreign_foreground").Details["name"] as string, "uyarıdaki süreç adı");
        r = logic.Evaluate(new DesktopSnapshot(explorerFg, new[] { ptWindow }, 1), policy, 5, T(16));
        Equal(0, CountEvents(r, "foreign_foreground"), "aynı durum için tekrar yok");
        r = logic.Evaluate(new DesktopSnapshot(explorerFg, new[] { ptWindow }, 1), policy, 5, T(46));
        Equal(1, CountEvents(r, "foreign_foreground"), "30 sn sonra hatırlatma");
        r = logic.Evaluate(new DesktopSnapshot(ptFg, new[] { ptWindow }, 1), policy, 5, T(47));
        Equal(1, CountEvents(r, "foreground_restored"), "izinli pencere geri döndü");

        // Alt+Tab and the desktop: students switch between Packet Tracer's windows all the time.
        // Logged like every switch, never a warning, however long they are in front.
        var quiet = new EnforcementLogic(999);
        var switcher11 = new ForegroundSnapshot(300, Explorer, "Görev Geçişi", "XamlExplorerHostIslandWindow");
        var switcher10 = new ForegroundSnapshot(300, Explorer, "Task Switching", "MultitaskingViewFrame");
        var desktop = new ForegroundSnapshot(300, Explorer, "Program Manager", "Progman");
        var folder = new ForegroundSnapshot(300, Explorer, "Belgeler", "CabinetWClass");
        EnforcementResult Front(EnforcementLogic l, ForegroundSnapshot fg, double at) =>
            l.Evaluate(new DesktopSnapshot(fg, new[] { ptWindow }, 1), policy, 5, T(at));
        Front(quiet, ptFg, 0);
        r = Front(quiet, switcher11, 1);
        Equal(1, CountEvents(r, "foreground_change"), "Alt+Tab olay kaydına yazılır");
        Equal(true, r.Events.First(e => e.Type == "foreground_change").Details["shell"], "kayıtta 'shell' işareti");
        r = Front(quiet, switcher11, 40);
        Equal(0, CountEvents(r, "foreign_foreground"), "Alt+Tab 39 sn önde: uyarı yok");
        r = Front(quiet, switcher10, 41);
        Equal(0, r.Events.Count, "Windows 10 Alt+Tab penceresi de aynı");
        r = Front(quiet, desktop, 42);
        r = Front(quiet, desktop, 300);
        Equal(0, CountEvents(r, "foreign_foreground"), "masaüstü dakikalarca önde: uyarı yok");
        r = Front(quiet, ptFg, 301);
        Equal(0, CountEvents(r, "foreground_restored"), "uyarı çıkmadıysa 'geri döndü' de yok (Alt+Tab)");
        // A folder window is the same explorer.exe, but it IS another window.
        r = Front(quiet, folder, 302);
        Equal(1, CountEvents(r, "foreground_change"), "klasör penceresi ayrı bir geçiş olarak yazılır");
        Equal(false, r.Events.First(e => e.Type == "foreground_change").Details["shell"], "klasör penceresi 'shell' değil");
        r = Front(quiet, folder, 308);
        Equal(1, CountEvents(r, "foreign_foreground"), "klasör penceresi 5 sn'den uzun önde: uyarı");
        // Passing through Alt+Tab does not cancel a warning that is already counting.
        var counting = new EnforcementLogic(999);
        Front(counting, ptFg, 0);
        Front(counting, folder, 1);
        Front(counting, switcher11, 3);
        r = Front(counting, folder, 4);
        Equal(0, CountEvents(r, "foreign_foreground"), "başka pencere 3 sn: henüz uyarı yok");
        r = Front(counting, folder, 6.5);
        Equal(1, CountEvents(r, "foreign_foreground"), "araya Alt+Tab girse de başka pencerenin süresi işler");
        // Recognised by class (any language) or, failing that, by title; only Windows' own Explorer.
        Check(policy.IsShellSurface(Explorer, "Shell_TrayWnd", ""), "görev çubuğu");
        Check(policy.IsShellSurface(@"c:\windows\EXPLORER.EXE", "progman", "Program Manager"), "büyük/küçük harf");
        Check(policy.IsShellSurface(Explorer, "BilinmeyenSinif", "Görev Geçişi"), "sınıfı bilinmese de başlığından tanınır");
        Check(!policy.IsShellSurface(Explorer, "CabinetWClass", "Belgeler"), "klasör penceresi kabuk yüzeyi değil");
        Check(!policy.IsShellSurface(@"D:\indirilenler\explorer.exe", "Progman", "Program Manager"), "başka yerdeki explorer.exe sayılmaz");
        Check(!policy.IsShellSurface(@"C:\Windows\System32\cmd.exe", "Progman", "Program Manager"), "başka program sayılmaz");
        Check(!policy.IsShellSurface(null, "Progman", "Program Manager"), "yolu bilinmeyen süreç sayılmaz");

        // No foreground window at all is neutral.
        r = logic.Evaluate(new DesktopSnapshot(null, new[] { ptWindow }, 1), policy, 5, T(48));
        Equal(0, r.Events.Count, "öndeki pencere yokken olay yok");

        // Helper (tool) window of a forbidden program: ignored unless it takes the foreground.
        r = logic.Evaluate(new DesktopSnapshot(ptFg, new[] { ptWindow, new ProcWindow(400, Overlay, "", false) }, 1), policy, 5, T(49));
        Equal(0, r.Kills.Count, "yardımcı pencere kapatılmaz");
        r = logic.Evaluate(new DesktopSnapshot(new ForegroundSnapshot(400, Overlay, ""), new[] { ptWindow, new ProcWindow(400, Overlay, "", false) }, 1), policy, 5, T(50));
        Equal(1, r.Kills.Count, "öne geçen izinsiz pencere kapatılır");

        // Strict mode kills every process with a visible window.
        var strict = new EnforcementLogic(999);
        r = strict.Evaluate(new DesktopSnapshot(ptFg, new[] { ptWindow, new ProcWindow(400, Overlay, "", false) }, 1), MakePolicy(appWindowsOnly: false), 5, T(0));
        Equal(1, r.Kills.Count, "katı kipte yardımcı pencere de kapatılır");

        // Windows programs are never killed, except the configured ones.
        r = strict.Evaluate(new DesktopSnapshot(ptFg, new[]
        {
            new ProcWindow(500, @"C:\Windows\System32\cmd.exe", "Komut İstemi", true),
            new ProcWindow(501, @"C:\Windows\System32\notepad.exe", "Adsız - Not Defteri", true),
            new ProcWindow(502, null, "korumalı", true),
        }, 1), policy, 5, T(1));
        Equal(1, r.Kills.Count, "Windows altında yalnızca istisna kapatılır");
        Equal(501, r.Kills.FirstOrDefault()?.Pid ?? 0, "Not Defteri kapatılır");

        // Monitors.
        var monitors = new EnforcementLogic(999);
        r = monitors.Evaluate(new DesktopSnapshot(ptFg, new[] { ptWindow }, 2), policy, 5, T(0));
        Equal(1, CountEvents(r, "monitor_change"), "başlangıçta 2 monitör: uyarı");
        r = monitors.Evaluate(new DesktopSnapshot(ptFg, new[] { ptWindow }, 2), policy, 5, T(1));
        Equal(0, CountEvents(r, "monitor_change"), "değişmedikçe tekrar yok");
        r = monitors.Evaluate(new DesktopSnapshot(ptFg, new[] { ptWindow }, 1), policy, 5, T(2));
        Equal(1, CountEvents(r, "monitor_change"), "monitör sayısı değişti: uyarı");
    }

    private static void FfmpegProviderTests()
    {
        Console.WriteLine("gömülü ffmpeg");
        var root = Path.Combine(Path.GetTempPath(), "sinavajan-test-" + Guid.NewGuid().ToString("N"));
        var agentDir = Path.Combine(root, "Öğrenci Şule", "Masaüstü");
        var unpackDir = Path.Combine(root, "Yerel Veri", "SinavAjan");
        Directory.CreateDirectory(agentDir);
        try
        {
            var payload = new byte[300_000];
            new Random(7).NextBytes(payload);
            byte[] packed;
            using (var buffer = new MemoryStream())
            {
                using (var gzip = new GZipStream(buffer, CompressionLevel.Fastest, leaveOpen: true))
                {
                    gzip.Write(payload);
                }
                packed = buffer.ToArray();
            }

            // Nothing embedded (development build): ffmpeg.exe is expected next to the agent.
            var beside = Path.Combine(agentDir, "ffmpeg.exe");
            using (var plain = new FfmpegProvider(agentDir, unpackDir, () => null))
            {
                Check(!plain.Embedded, "gömülü kopya yokken Embedded yanlış");
                Equal(beside, plain.FilePath, "gömülü kopya yokken ajanın klasörü kullanılır");
                Check(plain.Ensure() != null, "ffmpeg.exe yokken sorun bildirilir");
                File.WriteAllBytes(beside, payload);
                Check(plain.Ensure() == null, "ffmpeg.exe varken hazır");
            }
            Check(File.Exists(beside), "gömülü değilken ajanın klasöründeki dosya silinmez");

            // Embedded: leftovers of an earlier run are cleared, other files are left alone.
            Directory.CreateDirectory(unpackDir);
            var unpacked = Path.Combine(unpackDir, "ffmpeg.exe");
            var log = Path.Combine(unpackDir, "ajan.log");
            File.WriteAllBytes(unpacked, new byte[] { 1, 2, 3 });
            File.WriteAllBytes(unpacked + ".tmp", new byte[] { 1 });
            File.WriteAllText(log, "x");
            var opened = 0;
            var provider = new FfmpegProvider(agentDir, unpackDir, () =>
            {
                opened++;
                return new MemoryStream(packed);
            });
            Check(provider.Embedded, "gömülü kopya varken Embedded doğru");
            Equal(unpacked, provider.FilePath, "gömülü kopya %LOCALAPPDATA%\\SinavAjan altına açılır");
            Check(!File.Exists(unpacked) && !File.Exists(unpacked + ".tmp"), "önceki çalışmadan kalan kopya silinir");
            Check(File.Exists(log), "ajanın diğer dosyalarına dokunulmaz");

            Check(provider.Ensure() == null, "gömülü kopya açılır");
            Check(File.ReadAllBytes(unpacked).SequenceEqual(payload), "açılan dosya gömülü kopyayla aynı");
            Check(!File.Exists(unpacked + ".tmp"), "geçici dosya kalmaz");
            var before = opened;
            Check(provider.Ensure() == null && opened == before, "hazırken yeniden açılmaz");

            if (OperatingSystem.IsWindows())
            {
                // The agent keeps the file open: nobody else can replace or remove it.
                var replaced = true;
                try
                {
                    File.WriteAllBytes(unpacked, new byte[] { 9 });
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    replaced = false;
                }
                Check(!replaced, "ajan çalışırken kopya değiştirilemez");
                var removed = true;
                try
                {
                    File.Delete(unpacked);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    removed = false;
                }
                Check(!removed, "ajan çalışırken kopya silinemez");
                Check(File.ReadAllBytes(unpacked).SequenceEqual(payload), "kopya değişmedi");
            }
            else
            {
                File.Delete(unpacked); // e.g. removed by an antivirus
                Check(provider.Ensure() == null && File.Exists(unpacked), "silinen kopya yeniden açılır");
            }

            provider.Dispose();
            Check(!File.Exists(unpacked), "kapanışta kopya silinir");
            Check(provider.Ensure() != null, "kapandıktan sonra yeniden açılmaz");
            Check(File.Exists(log), "kapanışta ajanın diğer dosyaları kalır");

            // A broken embedded copy is reported, not run.
            using (var broken = new FfmpegProvider(agentDir, unpackDir, () => new MemoryStream(new byte[] { 1, 2, 3, 4 })))
            {
                Check(broken.Ensure() != null, "bozuk kopya sorun olarak bildirilir");
                Check(!File.Exists(broken.FilePath) && !File.Exists(broken.FilePath + ".tmp"), "bozuk kopyadan dosya oluşmaz");
            }
        }
        finally
        {
            try
            {
                Directory.Delete(root, recursive: true);
            }
            catch (IOException)
            {
            }
        }
    }

    private static void StudentNumberTests()
    {
        Console.WriteLine("öğrenci numarası");
        Check(StudentNumber.IsValid("2021000001"), "10 rakam geçerli");
        Check(StudentNumber.IsValid("0000000000"), "sıfırla başlayan 10 rakam geçerli");
        Check(!StudentNumber.IsValid("202100001"), "9 hane geçersiz");
        Check(!StudentNumber.IsValid("20210000011"), "11 hane geçersiz");
        Check(!StudentNumber.IsValid("20210000A1"), "harf içeren geçersiz");
        Check(!StudentNumber.IsValid("2021 00001"), "boşluk içeren geçersiz");
        Check(!StudentNumber.IsValid("٢٠٢١٠٠٠٠٠١"), "başka yazının rakamları geçersiz");
        Check(!StudentNumber.IsValid("") && !StudentNumber.IsValid(null), "boş geçersiz");
        Check(StudentNumber.Rule.Contains("10 haneli"), "kural öğrenciye açıkça söyleniyor");
    }

    private static void FfmpegTests()
    {
        Console.WriteLine("ffmpeg komutu");
        var settings = StreamSettings.From(
            new StreamConfig { User = "yerel", Pass = "yerel", Fps = 5, Width = 1280, BitrateKbps = 500 },
            new StreamDto { Url = "rtsp://192.168.1.10:8554/2021000001", User = "sinavajan", Pass = "p@ss:1/2", Fps = 3 });
        Equal("sinavajan", settings.User, "sunucunun kullanıcısı öncelikli");
        Equal(3, settings.Fps, "sunucunun fps değeri öncelikli");
        Equal(1280, settings.Width, "genişlik agent.json'dan");
        var joined = string.Join(' ', FfmpegCommand.Build(settings));
        Check(joined.Contains("-f gdigrab -framerate 3 -i desktop"), "gdigrab girişi");
        Check(joined.Contains("-vf scale='trunc(min(1280,iw)/2)*2':-2"), "ölçekleme: küçültür, küçük ekranı büyütmez");
        Check(joined.Contains("-c:v libx264 -preset superfast -profile:v baseline -tune zerolatency"), "kodlayıcı");
        Check(joined.Contains("-crf 23 -qcomp 1 -maxrate 500k -bufsize 1000k -g 30 -pix_fmt yuv420p"), "sabit kalite, bit hızı üst sınırı, 10 saniyede bir tam kare");
        Check(!joined.Contains("-b:v"), "sabit bit hızı yok: duran ekran yer tutmuyor");
        var tuned = StreamSettings.From(new StreamConfig(), new StreamDto { Url = "rtsp://h:8554/1", Fps = 6, BitrateKbps = 900, Crf = 24, KeyframeSeconds = 5 });
        Check(string.Join(' ', FfmpegCommand.Build(tuned)).Contains("-crf 24 -qcomp 1 -maxrate 900k -bufsize 1800k -g 30 "), "kalite ve tam kare aralığı sunucudan gelebiliyor");
        var wild = StreamSettings.From(new StreamConfig(), new StreamDto { Url = "rtsp://h:8554/1", Crf = 99, KeyframeSeconds = 0 });
        Check(wild.Crf == 40 && wild.KeyframeSeconds == 1, "sunucudan gelen uç değerler sınırlanıyor");
        Check(joined.EndsWith("-f rtsp -rtsp_transport tcp rtsp://sinavajan:p%40ss%3A1%2F2@192.168.1.10:8554/2021000001"), "RTSP hedefi ve kodlanmış şifre");
        Check(!FfmpegCommand.ForLog(FfmpegCommand.Build(settings), settings.Pass).Contains("p%40ss"), "günlükte şifre gizli");
        var fallback = StreamSettings.From(new StreamConfig(), new StreamDto { Url = "rtsp://h:8554/1" });
        Equal("sinavajan", fallback.User, "sunucu vermezse agent.json kullanıcısı");
        Equal("rtsp://a:b@h:8554/1", FfmpegCommand.UrlWithCredentials("rtsp://x:y@h:8554/1", "a", "b"), "var olan kimlik değiştirilir");
    }

    /// <summary>The kind of exam (network / Python) as the server describes it.</summary>
    private static void ExamKindTests()
    {
        Console.WriteLine("Sınav türü");
        // A server that says nothing about the kind (older than the kinds) runs a network exam.
        var old = JsonSerializer.Deserialize<SettingsDto>("{\"foreground_tolerance_s\":5,\"kill_countdown_s\":10}")!;
        Check(old.Exam == null, "eski sunucu sınav türü göndermez");
        var cisco = new ExamKind(old.Exam);
        Equal("cisco", cisco.Type, "tür gelmezse ağ sınavı");
        Equal("sinav.pka", cisco.FileName, "ağ sınavı dosya adı");
        Equal("Packet Tracer etkinliği (*.pka)|*.pka", cisco.DialogFilter, "ağ sınavı dosya penceresi süzgeci");
        Equal("pka", cisco.DefaultExtension, "ağ sınavı varsayılan uzantı");
        Check(cisco.WaitHint.Contains("Cisco hesabınızla") && cisco.OpenHint.Contains("File → Open"), "ağ sınavı yazıları");
        Equal(ExamKind.Default.Key, cisco.Key, "varsayılan tür ağ sınavıdır");

        const string json = "{\"exam\":{\"type\":\"python\",\"app\":\"VS Code\",\"app_in\":\"VS Code'da\"," +
                            "\"extensions\":[\".py\",\".ipynb\"],\"file_label\":\"Python dosyası\"," +
                            "\"file_name\":\"sinav.py\",\"wait_hint\":\"Bu sırada Visual Studio Code'u açın.\"," +
                            "\"open_hint\":\"VS Code'da Ctrl+O ile açabilirsiniz.\"}}";
        var python = new ExamKind(JsonSerializer.Deserialize<SettingsDto>(json)!.Exam);
        Equal("python", python.Type, "Python sınavı okunuyor");
        Equal("VS Code'da", python.AppIn, "programın adı sunucudan gelir");
        Equal("sinav.py", python.FileName, "Python sınavı dosya adı");
        Equal("Python dosyası (*.py;*.ipynb)|*.py;*.ipynb", python.DialogFilter, "Python dosya penceresi süzgeci");
        Equal("py", python.DefaultExtension, "Python varsayılan uzantı");
        Equal(".py ya da .ipynb", python.ExtensionText, "kabul edilen uzantılar yazıyla");
        Check(python.Accepts("cozum.py") && python.Accepts("ÇÖZÜM.PY") && python.Accepts("defter.ipynb"), "Python dosyaları kabul edilir");
        Check(!python.Accepts("sinav.pka") && !python.Accepts("cozum.py.txt") && !python.Accepts("py"), "başka türde dosya kabul edilmez");
        Equal(".ipynb", python.ExtensionOf("Defter.IPYNB"), "yükleme uzantısı dosyanınkidir");
        Equal(".py", python.ExtensionOf("adsiz"), "uzantı bilinmiyorsa olağan uzantı");
        Check(python.Key != cisco.Key, "tür değişince ekran yenilenir");

        // The file checks follow the kind of exam.
        Equal(SubmitProblem.None, SubmissionRules.Check("cozum.py", 900, "bb22", 20, "aa11", 10, python), "Python sınavında .py teslim edilir");
        Equal(SubmitProblem.WrongType, SubmissionRules.Check("sinav.pka", 900, "bb22", 20, "aa11", 10, python), "Python sınavında .pka reddedilir");
        Equal(SubmitProblem.WrongType, SubmissionRules.Check("cozum.py", 900, "bb22", 20, "aa11", 10, cisco), "ağ sınavında .py reddedilir");
        Equal(SubmitProblem.SameAsExamFile, SubmissionRules.Check("sinav.py", 900, "AA11", 20, "aa11", 10, python), "değişmemiş .py fark edilir");

        // A notebook was shared: it is saved as a notebook.
        var notebook = new ExamKind(new ExamDto { Type = "python", App = "VS Code", Extensions = { ".py", ".ipynb" }, FileName = "sinav.ipynb" });
        Equal("sinav.ipynb", notebook.FileName, "paylaşılan dosyanın uzantısı korunur");
        Equal("ipynb", notebook.DefaultExtension, "kaydetme penceresi o uzantıyı ekler");
        Equal("Sınav dosyası (*.py;*.ipynb)|*.py;*.ipynb", notebook.DialogFilter, "dosya türünün adı gelmezse genel ad");
        Equal("VS Code", notebook.AppIn, "ekli ad gelmezse programın adı");

        // What cannot be a file name or an extension is not used.
        var odd = new ExamKind(new ExamDto { Type = "x", App = "Uygulama", Extensions = { "PY ", "*.exe", "..", ".Txt" }, FileName = @"..\kotu.txt", FileLabel = "A|B" });
        Check(odd.Extensions.SequenceEqual(new[] { ".txt" }), "geçersiz uzantılar atılır");
        Equal("sinav.txt", odd.FileName, "klasör içeren dosya adı kullanılmaz");
        Equal("A B (*.txt)|*.txt", odd.DialogFilter, "süzgeç ayırıcısı addan çıkarılır");
        Equal("cisco", new ExamKind(new ExamDto { Type = "x", App = "Uygulama", Extensions = { "exe" } }).Type, "uzantısız tür ağ sınavına döner");
    }

    /// <summary>What the agent checks on the file a student picks in "Teslim et".</summary>
    private static void SubmissionRuleTests()
    {
        Console.WriteLine("Teslim öncesi dosya denetimi");
        const string examSha = "aa11";
        const long downloaded = 1_000_000;
        SubmitProblem Check2(string name, long length, string sha, long saved) =>
            SubmissionRules.Check(name, length, sha, saved, examSha, downloaded);

        Equal(SubmitProblem.None, Check2("sinav.pka", 5000, "bb22", downloaded + 50), "kaydedilmiş çalışma kabul edilir");
        Equal(SubmitProblem.None, Check2("ÇÖZÜM.PKA", 5000, "bb22", downloaded + 50), "uzantıda büyük/küçük harf fark etmez");
        Equal(SubmitProblem.SameAsExamFile, Check2("sinav.pka", 5000, "AA11", downloaded), "indirilen dosyanın aynısı fark edilir");
        Equal(SubmitProblem.SameAsExamFile, Check2("kopya.pka", 5000, "aa11", downloaded + 999), "aynı içerik, başka adla da fark edilir");
        Equal(SubmitProblem.SavedBeforeDownload, Check2("eski.pka", 5000, "cc33", downloaded - 1), "sınavdan önce kaydedilmiş dosya fark edilir");
        Equal(SubmitProblem.WrongType, Check2("odev.pkt", 5000, "bb22", downloaded + 50), ".pka olmayan dosya reddedilir");
        Equal(SubmitProblem.WrongType, Check2("sinav.pka.zip", 5000, "bb22", downloaded + 50), "çift uzantı reddedilir");
        Equal(SubmitProblem.Empty, Check2("sinav.pka", 0, "", downloaded + 50), "boş dosya reddedilir");
        Equal(SubmitProblem.TooBig, Check2("sinav.pka", SubmissionRules.MaxUploadBytes + 1, "bb22", downloaded + 50), "50 MB üstü reddedilir");
        Equal(SubmitProblem.None, SubmissionRules.Check("sinav.pka", 10, "bb22", 5, "", 0), "indirme bilgisi yoksa uyarı verilmez");

        Check(SubmissionRules.Blocks(SubmitProblem.WrongType) && SubmissionRules.Blocks(SubmitProblem.Empty)
              && SubmissionRules.Blocks(SubmitProblem.TooBig), "yanlış türde / boş / çok büyük dosya yüklenmez");
        Check(!SubmissionRules.Blocks(SubmitProblem.SameAsExamFile) && !SubmissionRules.Blocks(SubmitProblem.SavedBeforeDownload)
              && !SubmissionRules.Blocks(SubmitProblem.None), "şüpheli dosyada öğrenciye sorulur, engellenmez");

        // The note about the downloaded file survives a restart of the agent.
        var meta = JsonSerializer.Deserialize<ExamFileMeta>(JsonSerializer.Serialize(new ExamFileMeta
        {
            ExamId = "e1", Path = @"C:\Users\a\Desktop\sinav.pka", BaselineWriteTicks = 42, ExamSha256 = examSha,
        }))!;
        Check(meta.ExamSha256 == examSha && meta.BaselineWriteTicks == 42 && meta.ExamId == "e1", "sinav.json alanları");
        var status = JsonSerializer.Deserialize<ExamStatus>("{\"exam_state\":\"RUNNING\",\"submitted\":true}")!;
        Check(status.Submitted && status.ExamState == "RUNNING", "heartbeat 'submitted' alanı okunuyor");
        Check(!JsonSerializer.Deserialize<ExamStatus>("{\"exam_state\":\"RUNNING\"}")!.Submitted, "'submitted' yoksa false");

        // Optional time limit and planned start.
        var timed = JsonSerializer.Deserialize<ExamStatus>("{\"exam_state\":\"RUNNING\",\"ends_at\":1800000000.5,\"scheduled_at\":0}")!;
        Check(timed.EndsAt == 1800000000.5 && timed.ScheduledAt == 0, "heartbeat 'ends_at' / 'scheduled_at' alanları okunuyor");
        var lateAnswer = JsonSerializer.Deserialize<SubmitResponse>("{\"sha256\":\"ab\",\"filename\":\"1_A.pka\",\"late\":true}")!;
        Check(lateAnswer.Late && !JsonSerializer.Deserialize<SubmitResponse>("{\"sha256\":\"ab\"}")!.Late, "teslim yanıtındaki 'late' (geç teslim) alanı okunuyor");
        Check(status.EndsAt == 0 && status.ScheduledAt == 0, "süre ve planlama yoksa 0");
        Equal("Kalan süre: 34:12", ExamClock.Remaining(34 * 60 + 11.2), "geri sayım dakika:saniye");
        Equal("Kalan süre: 1:00", ExamClock.Remaining(60), "son dakika");
        Equal("Kalan süre: 0:07", ExamClock.Remaining(6.5), "son saniyeler");
        Equal("Kalan süre: 0:00", ExamClock.Remaining(-3), "süre bittiğinde eksiye düşmez");
        Equal("Kalan süre: 1:05:09", ExamClock.Remaining(65 * 60 + 9), "bir saatten uzun süre");
        Check(!ExamClock.InLastMinutes(601) && ExamClock.InLastMinutes(600) && ExamClock.InLastMinutes(12), "son 10 dakika sınırı");
        Equal("Sınıf: B-102", new ServerInfo { SinifAdi = "B-102" }.Display, "ad yazılmamışsa yalnızca sınıf gösterilir");
    }

    private static void DiscoveryParseTests()
    {
        Console.WriteLine("Keşif yanıtı");
        var sender = new IPEndPoint(IPAddress.Parse("192.168.2.10"), 47000);
        var json = "{\"ip\":\"192.168.2.10\",\"port\":8000,\"sinif_adi\":\"B-102\",\"ogretmen_adi\":\"Ayşe Öğretmen\",\"v\":1}";
        var info = Discovery.Parse(Encoding.UTF8.GetBytes(json), sender);
        Equal("192.168.2.10", info?.Host, "sunucu adresi");
        Equal(8000, info?.Port ?? 0, "port");
        Equal("Sınıf: B-102 — Ayşe Öğretmen", info?.Display, "gösterim metni");
        Equal("", info?.InstanceId, "kimliksiz (eski) yanıt");
        Check(Discovery.Parse(Encoding.UTF8.GetBytes("çöp"), sender) == null, "bozuk yanıt yok sayılır");

        // The same server seen over two adapters and loopback is listed once; another server stays.
        ServerInfo S(string host, string id, string sinif) => new() { Host = host, Port = 8000, InstanceId = id, SinifAdi = sinif, OgretmenAdi = "X" };
        var merged = Discovery.Distinct(new[]
        {
            S("172.21.192.1", "aaaa", "B-102"), S("127.0.0.1", "aaaa", "B-102"), S("10.1.0.35", "aaaa", "B-102"),
            S("10.1.0.99", "bbbb", "B-102"),
        });
        Equal(2, merged.Count, "aynı sunucu birden çok adaptörden bir kez listelenir");
        Equal("10.1.0.35", merged[0].Host, "LAN adresi tercih edilir");
        Equal("10.1.0.99", merged[1].Host, "aynı adlı ama farklı sunucu ayrı kalır");
        Equal(1, Discovery.Distinct(new[] { S("127.0.0.1", "", "B"), S("192.168.1.10", "", "B") }).Count, "kimliksiz yanıtlarda loopback kopyası atılır");
        Check(Discovery.Parse(Encoding.UTF8.GetBytes("{\"port\":8000}"), sender) == null, "adsız yanıt yok sayılır");
    }

    /// <summary>Talks to a running teacher server exactly like the real agent does.</summary>
    private static async Task IntegrationAsync(string? serverUrl)
    {
        Console.WriteLine("Sunucu ile uçtan uca");
        ServerInfo server;
        if (serverUrl != null)
        {
            var uri = new Uri(serverUrl);
            server = new ServerInfo { Host = uri.Host, Port = uri.Port };
        }
        else
        {
            var found = await Discovery.FindAsync(47000, TimeSpan.FromSeconds(5));
            Check(found.Count >= 1, "UDP keşif en az bir sunucu bulmalı");
            if (found.Count == 0) return;
            server = found[0];
            Console.WriteLine($"  keşif: {server.Display} ({server.Key})");
        }

        using var api = new ApiClient(server.Host, server.Port);
        var info = await api.GetInfoAsync();
        Check(info.SinifAdi.Length > 0, "/api/info sınıf adı");

        var numara = "9" + Random.Shared.Next(100000000, 999999999);   // 10 digits, like a real number
        var request = new LoginRequest
        {
            Numara = numara, Ad = "Çağrı", Soyad = "Işık", Hostname = "CORE-SMOKE",
            Mac = NetInfo.MacAddressFor(server.Host), AgentVersion = "smoke",
        };
        var session = await api.LoginAsync(request);
        api.Token = session.Token;
        Check(session.Token.Length > 20, "token");
        Check(session.Allowlist.Patterns.Count > 0, "izin listesi desenleri");
        Check(session.Allowlist.Version == session.AllowlistVersion, "izin listesi sürümü tutarlı");
        Check(session.Stream.Url.EndsWith(":8554/" + numara), $"yayın adresi ({session.Stream.Url})");
        Check(session.Settings.ForegroundToleranceS > 0, "ön pencere toleransı");
        Equal("Çağrı", session.Student.Ad, "Türkçe karakterli ad gidip geliyor");
        var policy = new Policy(session.Allowlist, @"C:\Windows", Array.Empty<string?>());
        // The program of the kind of exam this server runs is allowed; the other kind's is not.
        const string VsCode = @"C:\Users\ogrenci\AppData\Local\Programs\Microsoft VS Code\Code.exe";
        var pythonExam = new ExamKind(session.Settings.Exam).Type == "python";
        Equal(pythonExam ? PathClass.Forbidden : PathClass.Allowed, policy.Classify(Pt),
            pythonExam ? "Python sınavında Packet Tracer izinli değil" : "sunucunun listesiyle PT izinli");
        if (pythonExam) Equal(PathClass.Allowed, policy.Classify(VsCode), "Python sınavında VS Code izinli (kişiye özel kurulum)");
        Equal(PathClass.Forbidden, policy.Classify(@"C:\Windows\System32\notepad.exe"), "sunucunun listesiyle Not Defteri kapatılır");

        var status = await api.HeartbeatAsync(new HeartbeatRequest
        {
            FgProcess = "PacketTracer.exe", FgPath = Pt, FgTitle = "Cisco Packet Tracer", Monitors = 1,
            FfmpegAlive = false, ExamStateSeen = session.ExamState,
        });
        Check(status.ExamState is "WAITING" or "RUNNING" or "ENDED", $"heartbeat durumu ({status.ExamState})");
        Check(Math.Abs(status.ServerTime - NetInfo.UnixNow()) < 300, "sunucu saati");

        await api.SendEventAsync(new EventRequest
        {
            Type = "process_killed", Ts = NetInfo.UnixNow(),
            Details = new Dictionary<string, object?> { ["name"] = "chrome.exe", ["path"] = Chrome, ["title"] = "Şahin'in sekmesi" },
        });
        var config = await api.GetConfigAsync();
        Equal(session.Allowlist.Version, config.Allowlist.Version, "/api/config sürümü");

        try
        {
            using var bad = new ApiClient(server.Host, server.Port) { Token = "yanlis" };
            await bad.HeartbeatAsync(new HeartbeatRequest());
            Check(false, "geçersiz token reddedilmeli");
        }
        catch (ApiException ex)
        {
            Equal(401, ex.Status, "geçersiz token -> 401");
            Check(ex.Message.Length > 0, "Türkçe hata metni");
        }

        if (status.ExamState == "RUNNING")
        {
            var file = await api.DownloadExamFileAsync();
            Check(file.Length > 0, "sınav dosyası indirildi");
            // The file type of the kind of exam this server runs (.pka, .py ...).
            var kind = new ExamKind(config.Settings.Exam);
            var ext = kind.ExtensionOf(kind.FileName);
            Console.WriteLine($"  sınav türü: {kind.Type} ({kind.App}, {kind.ExtensionText})");
            var work = file.Concat(Encoding.UTF8.GetBytes("\ncore-smoke " + numara)).ToArray();
            Check(!status.Submitted, "teslimden önce heartbeat 'submitted' değil");
            try
            {
                await api.SubmitAsync(work, NetInfo.Sha256Hex(file), "bozuk" + ext, extension: ext);
                Check(false, "özeti tutmayan yükleme reddedilmeli");
            }
            catch (ApiException ex)
            {
                Equal(400, ex.Status, "özeti tutmayan yükleme -> 400");
            }
            var submit = await api.SubmitAsync(work, NetInfo.Sha256Hex(work), "Ağ çözümüm" + ext, extension: ext);
            Equal(NetInfo.Sha256Hex(work), submit.Sha256, "sunucunun SHA-256 değeri yerelle aynı");
            Check(submit.Verified, "sunucu dosyayı teslim klasöründen okuyup doğruladı");
            var after = await api.HeartbeatAsync(new HeartbeatRequest { ExamStateSeen = "RUNNING" });
            Check(after.Submitted, "teslimden sonra heartbeat 'submitted' bildiriyor");
            Equal($"{numara}_CagriIsik{ext}", submit.Filename, "teslim dosya adı");
            Console.WriteLine($"  teslim: {submit.Filename} {submit.Sha256[..16]}…");
        }
        else
        {
            try
            {
                await api.DownloadExamFileAsync();
                Check(false, "sınav başlamadan dosya verilmemeli");
            }
            catch (ApiException ex)
            {
                Equal(409, ex.Status, "sınav başlamadan dosya -> 409");
            }
            Console.WriteLine($"  (sınav {status.ExamState}; indirme/teslim adımı için sınavı başlatıp yeniden çalıştırın)");
        }

        try
        {
            using var dead = new ApiClient("127.0.0.1", 9);
            await dead.GetInfoAsync();
            Check(false, "kapalı porta bağlanılmamalı");
        }
        catch (ApiException ex)
        {
            Check(ex.IsNetwork, "ulaşılamayan sunucu ağ hatası olarak bildirilir");
        }
    }
}
