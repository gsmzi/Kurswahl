using GsmKurswahl.Domain;
using GsmKurswahl.Tests;

namespace GsmKurswahl.Application.Tests;

public class StudentSessionTests
{
    [Fact] public async Task NewProfileReevaluatesExistingChoiceWithoutChangingDraft()
    {
        var inf = TestData.Offer("INF-BF", "INF") with { Requirements = [Requirement.Informatics] };
        var catalog = TestData.Catalog with { Subjects = TestData.Catalog.Subjects.Add(new("INF", "Informatik")), Offers = TestData.Catalog.Offers.Add(inf) };
        var store = new MemoryStore();
        var old = new StudentSession(catalog, "demo-001", store, new(ProfileStatus.Verified, PriorEducation.Unknown with { InformaticsImp = Knowledge.Yes }));
        old.SetSelection("INF-BF", [1, 2, 3, 4]);
        await old.SaveAsync();
        var updated = new StudentSession(catalog, "demo-001", store, new(ProfileStatus.Verified, PriorEducation.Unknown with { InformaticsImp = Knowledge.No, InformaticsBridge = Knowledge.No }) { Revision = 4 });
        await updated.LoadAsync();
        Assert.Equal(old.Choice, updated.Choice);
        Assert.Contains(updated.Validation.Messages, m => m.Rule.Id == "PREREQUISITE-NO");
        Assert.Contains("Revision 4", updated.ProfileStatusText);
        Assert.Equal(1, store.Writes);
        var invalid = new StudentSession(catalog, "demo-001", store, new(ProfileStatus.ProfileInvalid, PriorEducation.Unknown));
        await invalid.LoadAsync();
        Assert.Equal(old.Choice, invalid.Choice);
        Assert.Contains(invalid.Validation.Messages, m => m.Rule.Id == "PROFILE-TRUST");
    }
    [Fact] public async Task SelectSaveLoadPreservesDraftAndDoesNotInflateRevisionOnUnchangedSave()
    {
        var store = new MemoryStore();
        var session = new StudentSession(TestData.Catalog, "demo-001", store);
        session.SetSelection("D-BF", [1, 2, 3, 4]);
        await session.SaveAsync(); await session.SaveAsync();
        Assert.Equal(1, store.Writes);
        var second = new StudentSession(TestData.Catalog, "demo-001", store);
        await second.LoadAsync();
        Assert.Single(second.Choice.Selections);
        Assert.Equal(ReviewStatus.Invalid, second.Validation.Status);
        Assert.Equal(SubmissionStatus.Draft, second.Choice.SubmissionStatus);
    }
    [Fact] public void PromotingBasicToLfReplacesItWithVisibleNoticeAndRejectsReverseDuplicate()
    {
        var catalog = TestData.Catalog with { Offers = [TestData.Offer(), TestData.Offer("D-LF", type: CourseType.Lf)] };
        var session = new StudentSession(catalog, "demo-001", new MemoryStore());
        session.SetSelection("D-BF", [1, 2]);
        session.SetSelection("D-LF", [1, 2, 3, 4]);
        Assert.Equal("D-LF", Assert.Single(session.Choice.Selections).OfferId);
        Assert.Contains("Basisfachbelegung wurde automatisch entfernt", session.LfChangeMessage);
        Assert.True(session.IsDirty);
        var choice = session.Choice;
        Assert.Throws<InvalidOperationException>(() => session.SetSelection("D-BF", [1, 2, 3, 4]));
        Assert.Equal(choice, session.Choice);
    }

    [Fact] public void UnavailableLfDoesNotRemoveBasicSelection()
    {
        var lf = TestData.Offer("D-LF", type: CourseType.Lf) with { Requirements = [Requirement.ContinuousBilingual] };
        var session = new StudentSession(TestData.Catalog with { Offers = [TestData.Offer(), lf] }, "demo-001", new MemoryStore());
        session.SetSelection("D-BF", [1, 2, 3, 4]);
        var before = session.Choice;
        Assert.Throws<InvalidOperationException>(() => session.SetSelection(lf.Id, [1, 2, 3, 4]));
        Assert.Equal(before, session.Choice);
        Assert.Empty(session.LfChangeMessage);
    }

    [Fact] public void PromotingBilingualBasicToNormalLfReplacesSubjectAcrossVariants()
    {
        var basic = TestData.Offer("BIO-BF-BILI", "BIO") with { Variant = CourseVariant.Bilingual, Requirements = [Requirement.ContinuousBilingual] };
        var lf = TestData.Offer("BIO-LF", "BIO", CourseType.Lf);
        var catalog = TestData.Catalog with { Subjects = [new("BIO", "Biologie")], Offers = [basic, lf] };
        var session = new StudentSession(catalog, "demo-001", new MemoryStore(),
            new(ProfileStatus.Verified, PriorEducation.Unknown with { ContinuousBilingual = Knowledge.Yes }));
        session.SetSelection(basic.Id, [1, 2, 3, 4]);
        session.SetSelection(lf.Id, [1, 2, 3, 4]);
        Assert.Equal(lf.Id, Assert.Single(session.Choice.Selections).OfferId);
        Assert.Contains("Biologie", session.LfChangeMessage);
    }
    [Fact] public async Task FailedSaveRetainsDirtyChoiceAndRevision()
    {
        var session = new StudentSession(TestData.Catalog, "demo-001", new MemoryStore { FailSave = true });
        session.SetSelection("D-BF", [1, 2]);
        await Assert.ThrowsAsync<IOException>(() => session.SaveAsync());
        Assert.True(session.IsDirty); Assert.Single(session.Choice.Selections); Assert.Equal(1, session.Choice.Revision);
    }
    [Fact] public async Task FailedLoadPreservesCurrentChoiceAndBlocksSaving()
    {
        var store = new MemoryStore { Value = new(TestData.Choice with { StudentId = "demo-other" }, "token") };
        var session = new StudentSession(TestData.Catalog, "demo-001", store);
        session.SetSelection("D-BF", [1, 2]);
        await Assert.ThrowsAsync<InvalidOperationException>(() => session.LoadAsync(discardChanges: true));
        Assert.Single(session.Choice.Selections); Assert.True(session.LoadFailed);
        await Assert.ThrowsAsync<InvalidOperationException>(() => session.SaveAsync());
        Assert.Equal(0, store.Writes);
    }
    [Fact] public async Task DirtyLoadNeedsExplicitDiscard()
    {
        var session = new StudentSession(TestData.Catalog, "demo-001", new MemoryStore());
        session.SetSelection("D-BF", [1, 2]);
        await Assert.ThrowsAsync<InvalidOperationException>(() => session.LoadAsync());
        Assert.True(session.IsDirty);
    }
    [Fact] public void MissingProfileCannotEnableBilingualOffer()
    {
        var offer = TestData.Offer() with { Variant = CourseVariant.Bilingual, Requirements = [Requirement.ContinuousBilingual] };
        var session = new StudentSession(TestData.Catalog with { Offers = [offer] }, "demo-001", new MemoryStore());
        Assert.Throws<InvalidOperationException>(() => session.SetSelection(offer.Id, [1, 2, 3, 4]));
    }
    [Fact] public async Task VanishedFileKeepsDraftAndNextSaveOnlyCreates()
    {
        var store = new MemoryStore();
        var session = new StudentSession(TestData.Catalog, "demo-001", store);
        session.SetSelection("D-BF", [1, 2]);
        await session.SaveAsync();
        store.Value = null; // file deleted or moved outside the application
        await session.LoadAsync();
        Assert.False(session.LoadFailed); Assert.True(session.IsDirty);
        Assert.Single(session.Choice.Selections);
        await session.SaveAsync();
        Assert.Equal(2, store.Writes); Assert.Null(store.LastExpectedToken);
    }
    [Fact] public async Task DiscardLoadWithoutAnyFileKeepsDraftAndAllowsSaving()
    {
        var store = new MemoryStore();
        var session = new StudentSession(TestData.Catalog, "demo-001", store);
        session.SetSelection("D-BF", [1, 2]);
        await session.LoadAsync(discardChanges: true);
        Assert.False(session.LoadFailed); Assert.Single(session.Choice.Selections);
        await session.SaveAsync();
        Assert.Equal(1, store.Writes);
    }
    [Fact] public void CatalogRuleViolationBlocksOfferWithRuleId()
    {
        var offer = TestData.Offer("INF-LF", "INF", CourseType.Lf);
        var session = new StudentSession(TestData.Catalog with { Subjects = [new("INF", "Informatik")], Offers = [offer] }, "demo-001", new MemoryStore());
        Assert.False(session.Availability(offer).CanSelect);
        var error = Assert.Throws<InvalidOperationException>(() => session.SetSelection(offer.Id, [1, 2, 3, 4]));
        Assert.Contains("CATALOG-", error.Message);
    }
    [Fact] public void ProductionCatalogAndUuidStudentAccepted()
    {
        var session = new StudentSession(TestData.Catalog with { IsDemo = false }, "11111111-1111-4111-8111-111111111111", new MemoryStore());
        Assert.Equal("11111111-1111-4111-8111-111111111111", session.Choice.StudentId);
    }

    [Fact] public async Task UpdatedCatalogOrRuleVersionLoadsDraftAndAllowsReplacingCancelledOffer()
    {
        var bili = TestData.Offer("BIO-BF-BILI", "BIO") with { Variant = CourseVariant.Bilingual, Requirements = [Requirement.ContinuousBilingual] };
        var normal = TestData.Offer("BIO-BF", "BIO");
        var initialCatalog = TestData.Catalog with { Version = "demo-v1", Subjects = [new("BIO", "Biologie")], Offers = [bili, normal] };
        var profile = new ProfileContext(ProfileStatus.Verified, PriorEducation.Unknown with { ContinuousBilingual = Knowledge.Yes });
        var store = new MemoryStore();
        var initial = new StudentSession(initialCatalog, "demo-001", store, profile);
        initial.SetSelection(bili.Id, [1, 2, 3, 4]);
        await initial.SaveAsync();

        var updatedCatalog = initialCatalog with
        {
            Version = "demo-v2-cancelled",
            Offers = [bili with { Status = OfferStatus.Cancelled }, normal]
        };
        var reloaded = new StudentSession(updatedCatalog, "demo-001", store, profile);
        await reloaded.LoadAsync();
        Assert.False(reloaded.LoadFailed);
        Assert.True(reloaded.IsDirty);
        Assert.Equal("demo-v2-cancelled", reloaded.Choice.OfferVersion);
        Assert.Single(reloaded.Choice.Selections, s => s.OfferId == bili.Id);
        Assert.Contains(reloaded.Validation.Messages, m => m.Rule.Id == "OFFER-SELECTION");
        Assert.DoesNotContain(reloaded.Validation.Messages, m => m.Rule.Id == "OFFER-VERSION");

        reloaded.SetSelection(normal.Id, [1, 2, 3, 4]);
        Assert.Equal(normal.Id, Assert.Single(reloaded.Choice.Selections).OfferId);
        await reloaded.SaveAsync();
        Assert.Equal(2, reloaded.Choice.Revision);
        Assert.False(reloaded.IsDirty);
    }

    [Fact]
    public async Task SelfServiceTestVersionStartsAtStepZeroAndUpdatesPrerequisitesWithoutLosingDraft()
    {
        var inf = TestData.Offer("INF-BF", "INF") with { Requirements = [Requirement.Informatics] };
        var bili = TestData.Offer("BIO-BF-BILI", "BIO") with { Variant = CourseVariant.Bilingual, Requirements = [Requirement.ContinuousBilingual] };
        var er = TestData.Offer("ER-BF", "ER");
        var kr = TestData.Offer("KR-BF", "KR");
        var f = TestData.Offer("F-BF", "F");
        var catalog = TestData.WorkflowCatalog with
        {
            Subjects = [.. TestData.WorkflowCatalog.Subjects, new("INF", "Informatik"), new("ER", "Evangelische Religion"), new("KR", "Katholische Religion"), new("F", "Französisch") { IsForeignLanguage = true }],
            Offers = [.. TestData.WorkflowCatalog.Offers, inf, bili, er, kr, f]
        };
        var store = new MemoryStore();
        var session = new StudentSession(catalog, "demo-testversion", store, allowSelfServicePrerequisites: true);

        Assert.True(session.AllowSelfServicePrerequisites);
        Assert.Equal(0, session.FirstStep);
        Assert.Equal(0, session.Step);
        Assert.Equal(ProfileStatus.Verified, session.Profile.Status);
        Assert.False(session.Availability(inf).CanSelect);
        Assert.False(session.Availability(bili).CanSelect);

        session.SetTestPrerequisites(new PriorEducation(
            Knowledge.Yes, Knowledge.No, Knowledge.Yes, Knowledge.Yes, "KR", [1, 2])
        {
            ContinuedLanguages = ["E", "F", "I"],
            ReligionEthicsPermission = Knowledge.Yes,
            ReligionEthicsExamPermission = Knowledge.Unknown,
            PermanentSportExemption = Knowledge.Yes
        });

        Assert.True(session.Availability(inf).CanSelect);
        Assert.True(session.Availability(bili).CanSelect);
        Assert.True(session.Availability(kr).CanSelect);
        Assert.False(session.Availability(er).CanSelect);

        session.NextStep();
        Assert.Equal(1, session.Step);
        session.SetSelection("D-LF", [1, 2, 3, 4]);
        session.PreviousStep();
        Assert.Equal(0, session.Step);
        session.PreviousStep();
        Assert.Equal(0, session.Step);

        session.NextStep();
        session.SetSelection("M-LF", [1, 2, 3, 4]);
        session.SetSelection("E-LF", [1, 2, 3, 4]);
        session.NextStep();
        Assert.Equal(2, session.Step);
        session.GoToStep(0);
        Assert.Equal(0, session.Step);
        Assert.Equal(3, session.Choice.Selections.Length);

        await session.SaveAsync();
        var reloaded = new StudentSession(catalog, "demo-testversion", store, allowSelfServicePrerequisites: true);
        await reloaded.LoadAsync();
        Assert.Equal(0, reloaded.Step);
        Assert.Equal(3, reloaded.Choice.Selections.Length);
    }

    [Fact]
    public void SetTestPrerequisitesRejectedInOfficialMode()
    {
        var session = new StudentSession(TestData.Catalog, "demo-001", new MemoryStore());
        Assert.False(session.AllowSelfServicePrerequisites);
        Assert.Equal(1, session.FirstStep);
        Assert.Equal(1, session.Step);
        Assert.Throws<InvalidOperationException>(() => session.SetTestPrerequisites(PriorEducation.Unknown));
    }

    [Fact]
    public void BioNormalAndBilingualSwitchWorksWhileBioIsPlannedOrally()
    {
        var bioNormal = TestData.Offer("BIO-BF", "BIO");
        var bioBili = TestData.Offer("BIO-BF-BILI", "BIO") with { Variant = CourseVariant.Bilingual, Requirements = [Requirement.ContinuousBilingual] };
        var d = TestData.Offer("D-LF", "D", CourseType.Lf);
        var m = TestData.Offer("M-LF", "M", CourseType.Lf);
        var e = TestData.Offer("E-LF", "E", CourseType.Lf);
        var g = TestData.Offer("G-BF", "G");
        var ch = TestData.Offer("CH-BF", "CH");
        var catalog = TestData.Catalog with
        {
            Subjects = [new("D", "Deutsch"), new("M", "Mathematik"), new("E", "Englisch"), new("G", "Geschichte"), new("BIO", "Biologie"), new("CH", "Chemie")],
            Offers = [d, m, e, g, bioNormal, bioBili, ch]
        };
        var profile = new ProfileContext(ProfileStatus.Verified, PriorEducation.Unknown with
        {
            ContinuousBilingual = Knowledge.Yes,
            ContinuedLanguages = ["E"]
        });
        var session = new StudentSession(catalog, "11111111-1111-4111-8111-111111111111", new MemoryStore(), profile);
        session.SetSelection(d.Id, [1, 2, 3, 4]);
        session.SetSelection(m.Id, [1, 2, 3, 4]);
        session.SetSelection(e.Id, [1, 2, 3, 4]);
        session.NextStep();
        session.SetOral("G", true);
        session.SetOral("BIO", true);
        session.NextStep();
        Assert.Contains("BIO", session.Choice.PlannedOralSubjects);

        session.ChooseTaskOption("PLAN-VARIANT-BIO", bioBili.Id, true);
        Assert.Contains(session.Choice.Selections, s => s.OfferId == bioBili.Id);
        Assert.DoesNotContain(session.Choice.Selections, s => s.OfferId == bioNormal.Id);
        Assert.Contains("BIO", session.Choice.PlannedOralSubjects);

        var switchBackTask = session.Tasks.First(t => t.OptionOfferIds.Contains(bioNormal.Id));
        session.ChooseTaskOption(switchBackTask.Id, bioNormal.Id, true);
        Assert.Contains(session.Choice.Selections, s => s.OfferId == bioNormal.Id);
        Assert.DoesNotContain(session.Choice.Selections, s => s.OfferId == bioBili.Id);
        Assert.Contains("BIO", session.Choice.PlannedOralSubjects);
    }

    [Fact]
    public async Task UpdatedAtNeverPrecedesCreatedAtOnClockSkew()
    {
        var createdInFuture = DateTimeOffset.UtcNow.AddHours(1);
        var existing = TestData.Choice with
        {
            CreatedAt = createdInFuture,
            UpdatedAt = createdInFuture
        };
        var store = new MemoryStore { Value = new(existing, "tok-1") };
        var session = new StudentSession(TestData.Catalog, existing.StudentId, store);
        await session.LoadAsync();
        session.SetSelection("D-BF", [1, 2, 3, 4]);
        Assert.True(session.Choice.UpdatedAt >= createdInFuture);
        await session.SaveAsync();
        Assert.True(store.Value!.Choice.UpdatedAt >= createdInFuture);
    }

    private sealed class MemoryStore : IChoiceStore
    {
        public StoredChoice? Value { get; set; }
        public bool FailSave { get; init; }
        public int Writes { get; private set; }
        public string? LastExpectedToken { get; private set; }
        public Task<StoredChoice?> LoadAsync(CancellationToken cancellationToken = default) => Task.FromResult(Value);
        public Task<StoredChoice> SaveAsync(CourseChoice choice, string? expectedToken, CancellationToken cancellationToken = default)
        {
            if (FailSave) throw new IOException("synthetic failure");
            LastExpectedToken = expectedToken;
            Writes++; Value = new(choice, Writes.ToString()); return Task.FromResult(Value);
        }
    }
}
