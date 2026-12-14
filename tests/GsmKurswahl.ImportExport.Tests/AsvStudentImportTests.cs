using System.Collections.Immutable;
using GsmKurswahl.Domain;

namespace GsmKurswahl.ImportExport.Tests;

/// <summary>ASV-BW format „GSM Export für Kurswahl“ – exclusively synthetic persons and demo IDs.</summary>
public sealed class AsvStudentImportTests
{
    private static ImportOrigin Origin => new("asv-demo.xlsx", "synthetic-hash", AsvStudentImport.MappingVersion, DateTimeOffset.UtcNow, "demo-beratung");

    private const string Csv =
        "ASV-ID;Familienname;Rufname;Klasse;Klassengruppe;Profil;Unterrichtsfächer\n" +
        "demo-asv-1;Muster;Demo;10a;bili;I;REV, D, M, E, F, I, BIO\n" +
        "demo-asv-2;Beispiel;Testa;10b;reg;IMP;RRK, D, M, E, L, IMP\n" +
        "demo-asv-3;Probe;Fiktiv;10c;reg;NWT;ETH, D, M, E, F, NWT, BRK-INF\n" +
        "demo-asv-4;Leer;Unbekannt;10c;;;\n" +
        "demo-asv-5;Doppel;Religion;10a;reg;NWT;REV, ETH, D, E, F\n";

    private static ImmutableArray<StudentImportRow> Preview(ImportTable source)
    {
        var converted = AsvStudentImport.Convert(source, 2029);
        return StudentTableImport.Preview(converted, StudentColumnMatcher.Match(converted.Headers), Origin, "demo-beratung");
    }

    [Fact]
    public void AbroadRowsKeepTheProfileAndLeaveMissingClass10SubjectsUnknown()
    {
        // Form of the real export (anonymised sample 14.12.2026): class „Auslandsaufenthalt“, group „1“,
        // profile present, subject list empty. Synthetic persons only.
        var table = StudentTableImport.Csv(
            "ASV-ID;Familienname;Rufname;Klasse;Klassengruppe;Profil;Unterrichtsfächer\n" +
            "demo-asv-7;Fern;Demo;Auslandsaufenthalt;1;IMP;\n" +
            "demo-asv-8;Weit;Demo;Auslandsaufenthalt;1;I;\n" +
            "demo-asv-9;Reise;Demo;Auslandsaufenthalt;1;NWT;\n");
        var rows = Preview(table);
        Assert.All(rows, r => Assert.Equal("", r.Error));
        var p = rows.Select(r => r.Candidate!.Student.Prerequisites).ToArray();
        Assert.Equal([(Knowledge.No, Knowledge.Yes), (Knowledge.Yes, Knowledge.No), (Knowledge.No, Knowledge.No)],
            p.Select(x => (x.ItalianProfile, x.InformaticsImp)).ToArray());
        Assert.All(p, x =>
        {
            Assert.Equal(Knowledge.Unknown, x.InformaticsBridge);
            Assert.Equal(Knowledge.Unknown, x.ContinuousBilingual);
            Assert.Null(x.ReligionEthicsGrade10);
            Assert.Empty(x.ContinuedLanguages);
        });
        Assert.All(rows, r => Assert.Equal("Auslandsaufenthalt", r.Candidate!.Student.ClassName));
    }

    [Fact]
    public void ConvertsProfileReligionLanguagesBridgeAndBilingualFromAsvCodes()
    {
        var table = StudentTableImport.Csv(Csv);
        Assert.True(AsvStudentImport.Detect(table));
        var rows = Preview(table);

        var italian = rows[0].Candidate!.Student;
        Assert.Equal("demo-asv-1", italian.ExternalStudentId);
        Assert.Equal(2029, italian.GraduationYear);
        Assert.Equal("10a/Muster.Demo", rows[0].Candidate!.HomeDirectory);
        Assert.Equal(Knowledge.Yes, italian.Prerequisites.ItalianProfile);
        Assert.Equal(Knowledge.No, italian.Prerequisites.InformaticsImp);
        Assert.Equal(Knowledge.No, italian.Prerequisites.InformaticsBridge);
        Assert.Equal(Knowledge.Yes, italian.Prerequisites.ContinuousBilingual);
        Assert.Equal("ER", italian.Prerequisites.ReligionEthicsGrade10);
        Assert.Equal(new[] { "E", "F", "I" }, italian.Prerequisites.ContinuedLanguages.ToArray());
        Assert.Null(italian.Prerequisites.SportExemptSemesters);

        var imp = rows[1].Candidate!.Student.Prerequisites;
        Assert.Equal((Knowledge.No, Knowledge.Yes, Knowledge.No, "KR"), (imp.ItalianProfile, imp.InformaticsImp, imp.ContinuousBilingual, imp.ReligionEthicsGrade10));
        Assert.Equal(new[] { "E", "L" }, imp.ContinuedLanguages.ToArray());

        var bridge = rows[2].Candidate!.Student.Prerequisites;
        Assert.Equal((Knowledge.No, Knowledge.No, Knowledge.Yes, "ETH"), (bridge.ItalianProfile, bridge.InformaticsImp, bridge.InformaticsBridge, bridge.ReligionEthicsGrade10));
    }

    [Fact]
    public void EmptyAsvFieldsStayUnknownAndAmbiguousReligionIsRejected()
    {
        var rows = Preview(StudentTableImport.Csv(Csv));
        var empty = rows[3].Candidate!.Student.Prerequisites;
        Assert.Equal(Knowledge.Unknown, empty.ItalianProfile);
        Assert.Equal(Knowledge.Unknown, empty.InformaticsImp);
        Assert.Equal(Knowledge.Unknown, empty.InformaticsBridge);
        Assert.Equal(Knowledge.Unknown, empty.ContinuousBilingual);
        Assert.Null(empty.ReligionEthicsGrade10);
        Assert.Empty(empty.ContinuedLanguages);

        Assert.Null(rows[4].Candidate);
        Assert.Contains("Religion", rows[4].Error);
    }

    [Fact]
    public void RecognizesAsvDefaultFieldNamesAndRejectsOtherTables()
    {
        var defaults = StudentTableImport.Csv(
            "Klasse;Rufname;Familienname;Schüler-ID;1. Schülerprofil Profilfach.Kurzform;Alle besuchten Unterrichtsfächer;Klassengruppe\n" +
            "10a;Demo;Muster;demo-asv-9;IMP;ETH, D, E, F, IMP;bili\n");
        Assert.True(AsvStudentImport.Detect(defaults));
        var row = Preview(defaults).Single();
        Assert.Empty(row.Error);
        Assert.Equal(Knowledge.Yes, row.Candidate!.Student.Prerequisites.InformaticsImp);
        Assert.Equal(Knowledge.Yes, row.Candidate.Student.Prerequisites.ContinuousBilingual);

        var internalTable = StudentTableImport.Csv("studentId;name;class;year\ndemo-001;Demo Eins;10a;2029\n");
        Assert.False(AsvStudentImport.Detect(internalTable));
        Assert.Throws<InvalidDataException>(() => AsvStudentImport.Convert(internalTable, 2029));

        var withoutName = StudentTableImport.Csv("ASV-ID;Klasse;Profil;Unterrichtsfächer\ndemo-asv-1;10a;NWT;D\n");
        Assert.Throws<InvalidDataException>(() => AsvStudentImport.Convert(withoutName, 2029));
    }

    [Fact]
    public void RealAsvUuidAndExtraLanguagesAccepted()
    {
        var table = StudentTableImport.Csv("ASV-ID;Familienname;Rufname;Klasse;Klassengruppe;Profil;Unterrichtsfächer\n00000000-0000-0000-0000-000000000001;Muster;Demo;10a;reg;NWT;ETH, D, SPA;\n");
        var row = Preview(table).Single();
        Assert.Empty(row.Error);
        Assert.NotNull(row.Candidate);
        Assert.Equal("00000000-0000-0000-0000-000000000001", row.Candidate!.Student.ExternalStudentId);
        Assert.Contains("SPA", row.Candidate.Student.Prerequisites.ContinuedLanguages);
    }

    [Fact]
    public void XlsxReaderStripsPhoneticRunsHandlesHiddenSheetsAndTrimsBlankColumns()
    {
        using var stream = new MemoryStream();
        using (var zip = new System.IO.Compression.ZipArchive(stream, System.IO.Compression.ZipArchiveMode.Create, true))
        {
            void Add(string name, string xml)
            {
                using var w = new StreamWriter(zip.CreateEntry(name).Open());
                w.Write(xml);
            }
            Add("[Content_Types].xml", "<?xml version=\"1.0\"?><Types xmlns=\"http://schemas.openxmlformats.org/package/2006/content-types\"><Default Extension=\"rels\" ContentType=\"application/vnd.openxmlformats-package.relationships+xml\"/><Default Extension=\"xml\" ContentType=\"application/xml\"/></Types>");
            Add("_rels/.rels", "<?xml version=\"1.0\"?><Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\"><Relationship Id=\"rId1\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument\" Target=\"xl/workbook.xml\"/></Relationships>");
            Add("xl/workbook.xml", "<?xml version=\"1.0\"?><workbook xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\" xmlns:r=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships\"><sheets><sheet name=\"Daten\" sheetId=\"1\" r:id=\"rId1\"/><sheet name=\"Hilfe\" sheetId=\"2\" state=\"hidden\" r:id=\"rId2\"/></sheets></workbook>");
            Add("xl/_rels/workbook.xml.rels", "<?xml version=\"1.0\"?><Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\"><Relationship Id=\"rId1\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/worksheet\" Target=\"worksheets\\sheet1.xml\"/><Relationship Id=\"rId2\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/worksheet\" Target=\"worksheets\\sheet2.xml\"/></Relationships>");
            Add("xl/sharedStrings.xml", "<?xml version=\"1.0\"?><sst xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\"><si><t>00000000-0000-0000-0000-000000000002</t><rPh sb=\"0\" eb=\"1\"><t>PHONETIC</t></rPh></si><si><t>Muster, Anna.</t></si></sst>");
            Add("xl/worksheets/sheet1.xml", "<?xml version=\"1.0\"?><worksheet xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\"><sheetData><row r=\"1\"><c r=\"A1\" t=\"inlineStr\"><is><t>studentId</t></is></c><c r=\"B1\" t=\"inlineStr\"><is><t>name</t></is></c><c r=\"C1\" t=\"inlineStr\"><is><t>class</t></is></c><c r=\"D1\" t=\"inlineStr\"><is><t>year</t></is></c><c r=\"E1\" t=\"inlineStr\"><is><t> </t></is></c></row><row r=\"2\"><c r=\"A2\" t=\"s\"><v>0</v></c><c r=\"B2\" t=\"s\"><v>1</v></c><c t=\"inlineStr\"><is><t>10b</t></is></c><c r=\"D2\"><v>2029</v></c><c r=\"E2\" t=\"inlineStr\"><is><t></t></is></c></row></sheetData></worksheet>");
            Add("xl/worksheets/sheet2.xml", "<?xml version=\"1.0\"?><worksheet xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\"><sheetData/></worksheet>");
        }
        var table = StudentTableImport.Xlsx(new MemoryStream(stream.ToArray()));
        Assert.Equal(4, table.Headers.Length);
        Assert.Single(table.Rows);
        Assert.Equal("00000000-0000-0000-0000-000000000002", table.Rows[0][0]);
        Assert.DoesNotContain("PHONETIC", table.Rows[0][0]);
        Assert.Equal("10b", table.Rows[0][2]);
        var preview = StudentTableImport.Preview(table, StudentColumnMatcher.Match(table.Headers), Origin, "demo-beratung");
        Assert.Single(preview);
        Assert.DoesNotContain(".", preview[0].Candidate!.HomeDirectory.Split('/').Last());
    }
}
