using System.Text.RegularExpressions;

namespace SinavAjan.Core;

/// <summary>
/// The kind of exam, as the server describes it: the program the student works in, the type of
/// the exam file and of the submission, and the texts that name them on the student's screen.
/// A server that says nothing about it (an older one) runs a network exam: Packet Tracer, .pka.
/// </summary>
public sealed class ExamKind
{
    private static readonly Regex ExtensionRule = new(@"^\.[a-z0-9]{1,10}$", RegexOptions.CultureInvariant);

    // Written out: Path.GetInvalidFileNameChars() depends on the system the code runs on.
    private static readonly char[] NotInFileNames = { '\\', '/', ':', '*', '?', '"', '<', '>', '|' };

    public static readonly ExamKind Default = new(null);

    /// <summary>"cisco", "python".</summary>
    public string Type { get; }

    /// <summary>The program of the exam as it is named in a sentence: "Packet Tracer".</summary>
    public string App { get; }

    /// <summary>"Packet Tracer'da" - the Turkish suffix comes from the server.</summary>
    public string AppIn { get; }

    /// <summary>Lower case, with the dot; never empty. The first one is the usual one.</summary>
    public IReadOnlyList<string> Extensions { get; }

    /// <summary>How the file type is named in the file windows: "Packet Tracer etkinliği".</summary>
    public string FileLabel { get; }

    /// <summary>The name the exam file is saved under unless the student types another.</summary>
    public string FileName { get; }

    /// <summary>What to do while waiting for the exam to start ("" = nothing to say).</summary>
    public string WaitHint { get; }

    /// <summary>How to open the downloaded file ("" = nothing to say).</summary>
    public string OpenHint { get; }

    public ExamKind(ExamDto? dto)
    {
        var extensions = (dto?.Extensions ?? new List<string>())
            .Select(item => (item ?? "").Trim().ToLowerInvariant())
            .Where(item => ExtensionRule.IsMatch(item))
            .Distinct()
            .ToList();
        if (dto == null || string.IsNullOrWhiteSpace(dto.App) || extensions.Count == 0)
        {
            Type = "cisco";
            App = "Packet Tracer";
            AppIn = "Packet Tracer'da";
            Extensions = new[] { ".pka" };
            FileLabel = "Packet Tracer etkinliği";
            FileName = "sinav.pka";
            WaitHint = "Bu sırada Packet Tracer'ı açıp Cisco hesabınızla giriş yapın ve “Keep me logged in” " +
                       "seçeneğini işaretleyin.";
            OpenHint = "Packet Tracer'da File → Open ile açabilirsiniz.";
            return;
        }

        Type = Clean(dto.Type, "sinav");
        App = Clean(dto.App, "");
        AppIn = Clean(dto.AppIn, App);
        Extensions = extensions;
        FileLabel = Clean(dto.FileLabel, "Sınav dosyası").Replace('|', ' ');
        WaitHint = Clean(dto.WaitHint, "");
        OpenHint = Clean(dto.OpenHint, "");

        // The server names the file after the one that was uploaded ("sinav.ipynb"); anything
        // that is not a plain file name of this exam's type is replaced by the usual name.
        var name = Clean(dto.FileName, "");
        var plain = name.Length > 0 && name.IndexOfAny(NotInFileNames) < 0 && !name.Any(char.IsControl)
                    && Accepts(name);
        FileName = plain ? name : "sinav" + Extensions[0];
    }

    private static string Clean(string? text, string fallback)
    {
        var value = string.Join(" ", (text ?? "").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        return value.Length > 0 ? value : fallback;
    }

    /// <summary>True when a file of this name can be the exam file or a submission.</summary>
    public bool Accepts(string fileName) =>
        Extensions.Any(ext => fileName.EndsWith(ext, StringComparison.OrdinalIgnoreCase));

    /// <summary>The extension a file of this name is uploaded under (the usual one if unknown).</summary>
    public string ExtensionOf(string fileName) =>
        Extensions.FirstOrDefault(ext => fileName.EndsWith(ext, StringComparison.OrdinalIgnoreCase)) ?? Extensions[0];

    /// <summary>".pka", or ".py ya da .ipynb".</summary>
    public string ExtensionText => string.Join(" ya da ", Extensions);

    /// <summary>For SaveFileDialog / OpenFileDialog: "Python dosyası (*.py;*.ipynb)|*.py;*.ipynb".</summary>
    public string DialogFilter
    {
        get
        {
            var patterns = string.Join(";", Extensions.Select(ext => "*" + ext));
            return $"{FileLabel} ({patterns})|{patterns}";
        }
    }

    /// <summary>Extension without the dot, as the save window adds it: the one of <see cref="FileName"/>.</summary>
    public string DefaultExtension => ExtensionOf(FileName).TrimStart('.');

    /// <summary>Changes whenever anything shown to the student changes.</summary>
    public string Key => string.Join("\n", Type, App, AppIn, string.Join(",", Extensions), FileLabel, FileName,
        WaitHint, OpenHint);
}
