using System.Text.Json;
using GsmKurswahl.Domain;

namespace GsmKurswahl.AdministrationStorage;

// Profile creation and distribution in the teacher app; no certificate or SID required.
public sealed class ProfileDistribution(IAdministrationStore store)
{
    public IssuedProfile Issue(StudentRecord record)
    {
        var current = store.Students().Single(s => s.Student.ExternalStudentId == record.Student.ExternalStudentId);
        if (current.Version != record.Version) throw new InvalidOperationException("Stammdaten geändert.");
        record = current;
        if (!record.MappingConfirmed || !Path.IsPathFullyQualified(record.HomeDirectory))
            throw new ArgumentException("Bestätigte Schüler-/Ordnerzuordnung erforderlich.");
        var previous = store.LatestProfile(record.Student.ExternalStudentId);
        var profile = new StudentProfile(SchemaVersions.Profile, (previous?.Profile.ProfileRevision ?? 0) + 1, record.Student.ExternalStudentId,
            record.WindowsUsername, record.Student.GraduationYear, DateTimeOffset.UtcNow, record.Student.Prerequisites)
        { DisplayName = record.Student.DisplayName, ClassName = record.Student.ClassName };
        var bytes = JsonSerializer.SerializeToUtf8Bytes(profile, DocumentJson.Options);
        if (bytes.Length > 65536) throw new ArgumentException("Profil überschreitet 64 KiB.");
        var issued = new IssuedProfile(profile, bytes);
        store.SaveProfile(issued);
        return issued;
    }
    public DistributionEntry Distribute(StudentRecord record, IssuedProfile issued, OfferCatalog? catalog = null)
    {
        var status = "verteilt"; var detail = "Einzelprofil verteilt; Schülerwahlen unverändert.";
        try
        {
            var current = store.Students().Single(s => s.Student.ExternalStudentId == record.Student.ExternalStudentId);
            if (current.Version != record.Version) throw new InvalidDataException("veraltet");
            record = current;
            var latest = store.LatestProfile(record.Student.ExternalStudentId);
            if (!record.MappingConfirmed || issued.Profile.StudentId != record.Student.ExternalStudentId
                || issued.Profile.GraduationYear != record.Student.GraduationYear
                || !string.Equals(issued.Profile.WindowsUsername, record.WindowsUsername, StringComparison.Ordinal)
                || JsonSerializer.Serialize(issued.Profile.Prerequisites, DocumentJson.Options) != JsonSerializer.Serialize(record.Student.Prerequisites, DocumentJson.Options)
                || latest?.Profile.ProfileRevision != issued.Profile.ProfileRevision
                || !latest.ProfileBytes.SequenceEqual(issued.ProfileBytes))
                throw new InvalidDataException("veraltet");
            if (!Path.IsPathFullyQualified(record.HomeDirectory) || !Directory.Exists(record.HomeDirectory)) throw new DirectoryNotFoundException();
            // The home folder must exist; only our own Kurswahl/Daten below it is created.
            var data = Directory.CreateDirectory(StudentFolderLayout.Data(record.HomeDirectory)).FullName;
            using var lease = new FileStream(Path.Combine(data, ".profil.lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
            var path = Path.Combine(data, "profil.json");
            var before = ReadExisting(path, ProfileLimit);
            if (before is not null)
            {
                var old = JsonSerializer.Deserialize<StudentProfile>(before, DocumentJson.Options);
                if (old is null || old.SchemaVersion != SchemaVersions.Profile || old.StudentId != issued.Profile.StudentId || old.GraduationYear != issued.Profile.GraduationYear)
                    throw new InvalidDataException("Profil_abweichend");
                if (old.ProfileRevision > issued.Profile.ProfileRevision) throw new InvalidDataException("veraltet");
                if (old.ProfileRevision == issued.Profile.ProfileRevision && !before.SequenceEqual(issued.ProfileBytes)) throw new InvalidDataException("Profil_abweichend");
            }
            if (catalog is not null)
            {
                ModelGuard.Catalog(catalog);
                if (catalog.GraduationYear != record.Student.GraduationYear) throw new InvalidDataException("Profil_abweichend");
                var catalogPath = Path.Combine(data, "fachangebot.json");
                var oldCatalog = ReadExisting(catalogPath, CatalogLimit);
                if (oldCatalog is not null)
                {
                    var parsed = JsonSerializer.Deserialize<OfferCatalog>(oldCatalog, DocumentJson.Options) ?? throw new JsonException();
                    ModelGuard.Catalog(parsed);
                    if (parsed.GraduationYear != catalog.GraduationYear) throw new InvalidDataException("Profil_abweichend");
                }
                Replace(catalogPath, JsonSerializer.SerializeToUtf8Bytes(catalog, DocumentJson.Options), oldCatalog);
            }
            Replace(path, issued.ProfileBytes, before);
        }
        catch (DirectoryNotFoundException) { status = "nicht_gefunden"; detail = "Bestätigtes Zielverzeichnis nicht erreichbar."; }
        catch (UnauthorizedAccessException) { status = "Zugriff_verweigert"; detail = "Keine Schreibberechtigung am Ziel."; }
        catch (InvalidDataException ex) { status = ex.Message; detail = "Profil oder Verwaltungsstand abweichend; Vorschau erneuern und Zuordnung prüfen."; }
        catch (Exception ex) when (ex is JsonException or ArgumentException) { status = "Profil_abweichend"; detail = "Vorhandenes Profil oder Fachangebot ist ungültig. Dateien prüfen."; }
        catch (IOException) { status = "Zugriff_verweigert"; detail = "Ziel gesperrt, verändert oder Schreibvorgang fehlgeschlagen; Wiederholung erforderlich."; }
        var entry = new DistributionEntry(Guid.NewGuid(), record.Student.ExternalStudentId, issued.Profile.ProfileRevision, DateTimeOffset.UtcNow, status, detail);
        store.LogDistribution(entry); return entry;
    }
    /// <summary>
    /// Copies the published pupil program into the confirmed pupil folder and records every file with its hash, so
    /// the final collection can later remove exactly these unchanged copies. Foreign or modified files are never replaced.
    /// </summary>
    public DistributionEntry DeliverProgram(StudentRecord record, string sourceDirectory) => DeliverProgram(record, StudentProgramSource.Load(sourceDirectory));
    // A whole cohort reuses one loaded source, so the ~100 MB program is read and hashed only once.
    public DistributionEntry DeliverProgram(StudentRecord record, StudentProgramSource program)
    {
        var status = "verteilt"; var detail = "Schülerprogramm bereitgestellt.";
        try
        {
            if (store is not SqliteAdministrationStore sql) throw new InvalidOperationException("Programmverteilung benötigt den lokalen Lehrerbestand.");
            if (!record.MappingConfirmed || !Path.IsPathFullyQualified(record.HomeDirectory) || !Directory.Exists(record.HomeDirectory)) throw new DirectoryNotFoundException();
            var target = StudentFolderLayout.Program(record.HomeDirectory);
            if (target.StartsWith(program.Directory.TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
                throw new ArgumentException("Der Schülerordner darf nicht im Quellordner des Schülerprogramms liegen.");
            var previous = sql.LatestProgramDelivery(record.Student.ExternalStudentId)?.Files.ToDictionary(f => f.Path, f => f.Sha256, StringComparer.OrdinalIgnoreCase) ?? [];
            var files = program.Files;
            // Check every target first; nothing is written if any existing file is foreign or changed.
            var remove = new List<string>();
            foreach (var (relative, _, token) in files)
            {
                var path = Path.Combine(target, relative);
                if (!File.Exists(path)) continue;
                var current = StudentFolderCleanup.Token(File.ReadAllBytes(path));
                if (current == token || previous.TryGetValue(relative, out var known) && known == current) continue;
                remove.Add($"den Unterordner „{Path.Combine(StudentFolderLayout.RootFolder, StudentFolderLayout.ProgramFolder)}“"); break;
            }
            var launcher = StudentFolderLayout.Launcher(record.HomeDirectory);
            var launcherBytes = StudentFolderCleanup.LauncherBytes;
            var existingLauncher = File.Exists(launcher) ? File.ReadAllBytes(launcher) : null;
            if (existingLauncher is not null && !existingLauncher.AsSpan().SequenceEqual(launcherBytes))
                remove.Add($"die Startdatei „{Path.Combine(StudentFolderLayout.RootFolder, StudentFolderLayout.LauncherFile)}“");
            if (remove.Count > 0)
            {
                detail = $"Im Schülerordner liegen veränderte Programmdateien; sie werden nicht überschrieben. Löschen Sie dort {string.Join(" und ", remove)}.";
                throw new InvalidDataException("Programm_abweichend");
            }
            foreach (var (relative, bytes, token) in files)
            {
                var path = Path.Combine(target, relative);
                if (File.Exists(path) && new FileInfo(path).Length == bytes.Length && StudentFolderCleanup.Token(File.ReadAllBytes(path)) == token) continue;
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                Replace(path, bytes, File.Exists(path) ? File.ReadAllBytes(path) : null);
            }
            foreach (var (relative, hash) in previous.Where(p => !files.Any(f => string.Equals(f.Relative, p.Key, StringComparison.OrdinalIgnoreCase))))
            {
                var path = Path.Combine(target, relative);
                if (File.Exists(path) && StudentFolderCleanup.Token(File.ReadAllBytes(path)) == hash) File.Delete(path);
            }
            if (existingLauncher is null) { Directory.CreateDirectory(Path.GetDirectoryName(launcher)!); Replace(launcher, launcherBytes, null); }
            sql.RecordProgramDelivery(new(1, Guid.NewGuid(), record.Student.ExternalStudentId, DateTimeOffset.UtcNow, StudentFolderCleanup.ProgramFolder,
                [.. files.Select(f => new DeliveredFile(f.Relative, f.Token))]));
        }
        catch (DirectoryNotFoundException) { status = "nicht_gefunden"; detail = "Bestätigtes Zielverzeichnis nicht erreichbar."; }
        catch (UnauthorizedAccessException) { status = "Zugriff_verweigert"; detail = "Keine Schreibberechtigung am Ziel."; }
        catch (InvalidDataException ex) when (ex.Message == "Programm_abweichend") { status = ex.Message; } // detail says what to delete
        // A wrong source or store must not abort the delivery to all remaining pupils of a batch.
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or InvalidDataException) { status = "Programmquelle_ungeeignet"; detail = ex.Message; }
        catch (IOException ex) when ((ex.HResult & 0xFFFF) is 0x27 or 0x70 or 0x50F) { status = "Speicher_voll"; detail = "Im Schülerordner ist kein Speicherplatz mehr frei."; }
        catch (IOException) { status = "Zugriff_verweigert"; detail = "Programmdatei gesperrt (Programm geöffnet?) oder Schreibvorgang fehlgeschlagen."; }
        // Without the program a pupil cannot choose. The failure is logged after the delivered profile, so nobody counts as
        // supplied until a later distribution has succeeded (see TeacherDashboard).
        var entry = new DistributionEntry(Guid.NewGuid(), record.Student.ExternalStudentId, store.LatestProfile(record.Student.ExternalStudentId)?.Profile.ProfileRevision ?? 0,
            DateTimeOffset.UtcNow, status, status == "verteilt" ? detail : "Schülerprogramm: " + detail);
        if (status != "verteilt") store.LogDistribution(entry);
        return entry;
    }
    private const int ProfileLimit = 64 * 1024;
    // The offer catalog is much larger than a profile and grows with the number of offers.
    private const int CatalogLimit = 4 * 1024 * 1024;
    private static byte[]? ReadExisting(string path, int limit)
    {
        if (!File.Exists(path)) return null;
        using var input = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        if (input.Length > limit) throw new InvalidDataException("Profil_abweichend");
        var bytes = new byte[(int)input.Length]; input.ReadExactly(bytes); return bytes;
    }
    private static void Replace(string path, byte[] bytes, byte[]? expected)
    {
        var temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        var committed = false;
        try
        {
            using (var file = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None)) { file.Write(bytes); file.Flush(true); }
            var actual = File.Exists(path) ? File.ReadAllBytes(path) : null;
            if ((expected is null) != (actual is null) || (expected is not null && !expected.SequenceEqual(actual!))) throw new IOException("Konkurrenzänderung.");
            WorkspaceTransfer.AdministrationFileIO.ReplaceWithRetry(temp, path);
            committed = true;
        }
        finally { if (!committed && File.Exists(temp)) try { File.Delete(temp); } catch { } }
    }
}
