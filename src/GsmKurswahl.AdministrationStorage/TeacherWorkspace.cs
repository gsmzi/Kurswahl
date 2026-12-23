using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
using GsmKurswahl.Domain;

namespace GsmKurswahl.AdministrationStorage;

/// <summary>Versioned workspace (local folder or network drive). Missing registered databases are errors, never empty replacements.</summary>
public sealed class TeacherWorkspace
{
    public static string DefaultRoot => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "GSM-Kurswahl", "Lehrerverwaltung");
    public string Root { get; }
    private readonly string path;
    private string? token;
    public TeacherWorkspaceDocument Document { get; private set; }
    public TeacherYear? Active => Document.Years.SingleOrDefault(y => y.Catalog.GraduationYear == Document.ActiveYear);
    public TeacherWorkspace(string root)
    {
        Root = Path.GetFullPath(root);
        // Local folder or network drive (home drive U: in the pedagogical network); workspace.json is replaced atomically.
        path = Path.Combine(Root, "workspace.json");
        var bytes = Read(path);
        Document = bytes is null ? new(CurrentSchema, null, []) : Parse(bytes);
        token = Token(bytes);
    }
    /// <summary>workspace.json is missing although this folder already holds a stock: never offer an empty start then.</summary>
    public static bool IndexMissing(string root) => Directory.Exists(root) && !File.Exists(Path.Combine(root, "workspace.json"))
        && (CanRestoreIndex(root) || Directory.EnumerateDirectories(root, "Abitur-*").Any(d => File.Exists(Path.Combine(d, "verwaltung.db"))));
    public static bool CanRestoreIndex(string root) => File.Exists(Path.Combine(root, "workspace.json.bak"));
    /// <summary>Copies the checked backup back; an existing file is never replaced.</summary>
    public static void RestoreIndex(string root)
    {
        var target = Path.Combine(root, "workspace.json");
        _ = Parse(File.ReadAllBytes(target + ".bak"));
        File.Copy(target + ".bak", target, overwrite: false);
    }
    // 3 (Version 1.0, 20.11.2026): clean baseline for workspace.json and the .gsm-transfer manifest. Development
    // formats before 1.0 (v1, v2) are rejected unchanged; they always referred to pre-1.0 databases.
    public const int CurrentSchema = 3;
    internal static byte[] RequireCurrent(byte[] bytes, string container)
    {
        var root = JsonNode.Parse(bytes, documentOptions: new() { MaxDepth = 32 }) as JsonObject ?? throw new InvalidDataException($"{container}: ungültiges JSON.");
        var version = root["schemaVersion"]?.GetValueKind() == JsonValueKind.Number ? root["schemaVersion"]!.GetValue<int>() : 0;
        if (version is > 0 and < CurrentSchema)
            throw new InvalidDataException($"{container} stammt aus einem Entwicklungsstand vor Version 1.0 und wird nicht übernommen. Datei bleibt unverändert; bitte neu anlegen.");
        if (version != CurrentSchema) throw new InvalidDataException($"{container}: Schemaversion {version} wird nicht unterstützt; keine Migration.");
        return bytes;
    }
    private const int MaximumWorkspaceBytes = 4 * 1024 * 1024;
    private static TeacherWorkspaceDocument Parse(byte[] bytes)
    {
        if (bytes.Length > MaximumWorkspaceBytes) throw new InvalidDataException("Jahrgangsverwaltung zu groß.");
        var value = JsonSerializer.Deserialize<TeacherWorkspaceDocument>(RequireCurrent(bytes, "Jahrgangsverwaltung"), DocumentJson.Options) ?? throw new InvalidDataException("Leere Jahrgangsverwaltung.");
        if (value.SchemaVersion != CurrentSchema || value.Years.IsDefault || (value.Years.Length > 0 && value.ActiveYear is null) || value.Years.Select(y => y.Catalog.GraduationYear).Distinct().Count() != value.Years.Length
            || (value.ActiveYear is not null && !value.Years.Any(y => y.Catalog.GraduationYear == value.ActiveYear)))
            throw new InvalidDataException("Unbekannte oder ungültige Jahrgangsverwaltung; keine automatische Migration.");
        var databases = new HashSet<string>(DatabasePathComparer);
        foreach (var year in value.Years)
        {
            ModelGuard.Catalog(year.Catalog);
            if (!Enum.IsDefined(year.Step) || !Path.IsPathFullyQualified(year.DatabasePath) || string.IsNullOrWhiteSpace(year.Actor))
                throw new InvalidDataException("Ungültige Jahrgangseinstellungen.");
            if (!databases.Add(Path.GetFullPath(year.DatabasePath)))
                throw new InvalidDataException("Dieselbe Verwaltungsdatei ist mehreren Abiturjahrgängen zugeordnet. Bitte die Zuordnung prüfen.");
        }
        return value;
    }
    private static byte[]? Read(string file)
    {
        try
        {
            using var input = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read);
            if (input.Length > MaximumWorkspaceBytes) throw new InvalidDataException("Jahrgangsverwaltung zu groß.");
            var bytes = new byte[(int)input.Length]; input.ReadExactly(bytes); return bytes;
        }
        catch (FileNotFoundException) { return null; }
        catch (DirectoryNotFoundException) { return null; }
    }
    private static string? Token(byte[]? bytes) => bytes is null ? null : Convert.ToHexString(SHA256.HashData(bytes));
    private static StringComparer DatabasePathComparer => OperatingSystem.IsWindows() || OperatingSystem.IsMacOS()
        ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;

    private void Save(TeacherWorkspaceDocument value, Action? prepareDatabase = null)
    {
        var bytes = JsonSerializer.SerializeToUtf8Bytes(value, DocumentJson.Options); _ = Parse(bytes);
        Directory.CreateDirectory(Root);
        using var lease = new FileStream(path + ".lock", FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
        if (Token(Read(path)) != token) throw new IOException("Jahrgangsverwaltung inzwischen geändert. Anwendung neu öffnen.");
        var temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        var committed = false;
        try
        {
            using (var output = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None)) { output.Write(bytes); output.Flush(true); }
            // Only publish the new database after the version check, under the workspace lock.
            prepareDatabase?.Invoke();
            WorkspaceTransfer.AdministrationFileIO.ReplaceWithRetry(temp, path, path + ".bak");
            committed = true;
            Document = value; token = Token(bytes);
        }
        finally { if (!committed && File.Exists(temp)) try { File.Delete(temp); } catch { } }
    }
    public void Create(OfferCatalog catalog, string actor)
    {
        if (Document.Years.Any(y => y.Catalog.GraduationYear == catalog.GraduationYear)) throw new InvalidOperationException("Dieser Jahrgang ist bereits eingerichtet. Bitte auswählen.");
        var database = Path.Combine(Root, "Abitur-" + catalog.GraduationYear, "verwaltung.db");
        if (File.Exists(database)) throw new IOException("Vorhandene Verwaltungsdatei ohne Zuordnung. Über Einstellungen ausdrücklich einbinden.");
        var year = new TeacherYear(catalog, database, YearSetupStep.Offer, actor);
        AddYear(year, () => { using var created = SqliteAdministrationStore.CreateNew(database); });
    }
    internal void AddYear(TeacherYear year, Action prepareDatabase) =>
        Save(Document with { ActiveYear = year.Catalog.GraduationYear, Years = Document.Years.Add(year) }, prepareDatabase);
    public SqliteAdministrationStore OpenActive()
    {
        var year = Active ?? throw new InvalidOperationException("Kein aktiver Jahrgang.");
        if (!File.Exists(year.DatabasePath)) throw new FileNotFoundException("Der gespeicherte Lehrerbestand fehlt. Speicherort prüfen; es wird kein leerer Ersatz angelegt.", year.DatabasePath);
        return new SqliteAdministrationStore(year.DatabasePath);
    }
    public void Update(TeacherYear year)
    {
        var index = Enumerable.Range(0, Document.Years.Length).FirstOrDefault(i => Document.Years[i].Catalog.GraduationYear == year.Catalog.GraduationYear, -1);
        if (index < 0 || year.DatabasePath != Document.Years[index].DatabasePath) throw new InvalidOperationException("Unbekannter oder abweichender Jahrgang.");
        Save(Document with { Years = Document.Years.SetItem(index, year) });
    }
    public void Activate(int year)
    {
        if (!Document.Years.Any(y => y.Catalog.GraduationYear == year)) throw new ArgumentException("Jahrgang nicht vorhanden.");
        Save(Document with { ActiveYear = year });
    }
    public void Attach(OfferCatalog catalog, string databasePath, string actor)
    {
        if (!File.Exists(databasePath)) throw new FileNotFoundException("Vorhandene Verwaltungsdatei auswählen.");
        if (Document.Years.Any(y => y.Catalog.GraduationYear == catalog.GraduationYear)) throw new InvalidOperationException("Jahrgang bereits vorhanden; bestehende Zuordnung bleibt erhalten.");
        var fullPath = Path.GetFullPath(databasePath);
        if (Document.Years.Any(y => DatabasePathComparer.Equals(Path.GetFullPath(y.DatabasePath), fullPath)))
            throw new InvalidDataException("Diese Verwaltungsdatei ist bereits einem anderen Abiturjahrgang zugeordnet.");
        using var existing = new SqliteAdministrationStore(fullPath);
        var students = existing.Students();
        if (students.Any(s => s.Student.GraduationYear != catalog.GraduationYear))
            throw new InvalidDataException("Die ausgewählte Verwaltungsdatei enthält Schüler eines anderen Abiturjahrgangs.");
        var year = new TeacherYear(catalog, fullPath, YearSetupStep.Import, actor);
        Save(Document with { ActiveYear = catalog.GraduationYear, Years = Document.Years.Add(year) });
    }
}
