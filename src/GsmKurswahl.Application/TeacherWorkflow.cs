namespace GsmKurswahl.Application;

/// <summary>Where a suggested step of the teacher program leads to. The window maps each value to a page and filter.</summary>
public enum TeacherTarget
{
    Conflicts, Import, Distribution, Collection, FinalCollection, BringBack, OpenTransfer,
    MissingChoices, Violations, Results, Reselections, Planning, Asv
}

/// <summary>
/// The single suggested next step. <paramref name="Step"/> is the number in the eight-step workflow the teacher program
/// shows everywhere; the second action is offered when the program cannot know which of two situations applies.
/// </summary>
public sealed record TeacherNextStep(int Step, string Text, string Action, TeacherTarget Target,
    string? SecondAction = null, TeacherTarget? SecondTarget = null);

/// <summary>
/// Decides „Als Nächstes“ from the figures of the year only. Organisational guidance, no academic rule: it never says
/// that a choice is approved. The package copy in the pedagogical network and the copy in the administration network
/// get different suggestions, because folders are only reachable in the former.
/// </summary>
public static class TeacherWorkflow
{
    public const int Steps = 8;

    /// <param name="foldersReachable">The pupils' folders can be read here. Without them nothing can be collected or cleared, so neither is suggested.</param>
    public static TeacherNextStep Next(TeacherDashboard s, int conflicts, bool inPedagogicalNetwork, DateOnly? deadline, DateOnly today, bool foldersReachable = false)
    {
        foldersReachable |= inPedagogicalNetwork;
        if (conflicts > 0)
            return new(4, conflicts == 1 ? "Bei einer Person widersprechen sich Schülerwahl und Lehrerbestand. Entscheiden Sie, welche Wahl gilt."
                : $"Bei {conflicts} Personen widersprechen sich Schülerwahl und Lehrerbestand. Entscheiden Sie, welche Wahl gilt.", "Konflikte prüfen", TeacherTarget.Conflicts);
        if (s.Students == 0)
            return new(2, "Für diesen Jahrgang fehlen noch die Schüler.", "Schülerliste importieren", TeacherTarget.Import);
        if (s.DeliveryPending > 0)
        {
            var who = s.DeliveredOnce == 0 ? $"Die Schülerdateien sind noch nicht verteilt ({s.DeliveryPending} Personen)."
                : (s.DeliveryPending == 1 ? "Eine Person braucht" : $"{s.DeliveryPending} Personen brauchen") + " neue Schülerdateien, weil etwas neu ist oder geändert wurde (Person, Fachangebot, Abgabetermin, Vorbildung oder Ordner).";
            return inPedagogicalNetwork
                ? new(3, who + " Vorhandene Kurswahlen bleiben beim Verteilen erhalten.", "Schülerdateien verteilen", TeacherTarget.Distribution)
                : new(3, who + " Das geht nur im pädagogischen Netz: Nehmen Sie dafür das Paket mit. Ist das Paket dort schon in Arbeit, ändern Sie hier nichts, bis der Stand zurück ist.",
                    "Schülerdateien verteilen", TeacherTarget.Distribution, "Stand ist zurück: Transportdatei öffnen", TeacherTarget.OpenTransfer);
        }
        if (s.StillChoosing > 0)
        {
            var progress = $"{s.Choices} von {s.Students} Kurswahlen sind eingelesen" + (s.Unfinished > 0 ? $", davon {s.Unfinished} noch nicht fertig" : "")
                + $". {s.StillChoosing} {(s.StillChoosing == 1 ? "Person hat" : "Personen haben")} noch nicht gewählt.";
            // A state brought over during the choice: here it can only be looked at, the next one from there replaces it.
            if (!foldersReachable && s.Collected == 0)
                return new(4, progress + " Eingesammelt wird im pädagogischen Netz. Ändern Sie hier noch nichts: Der nächste Stand von dort ersetzt diesen.", "Stand der Wahlen ansehen", TeacherTarget.Collection,
                    "Stand ist zurück: Transportdatei öffnen", TeacherTarget.OpenTransfer);
            if (s.Collected > 0)
                return new(4, progress + (foldersReachable ? " Diese Ordner wurden nicht geräumt; neue Wahlen werden weiter eingelesen." : " Diese Ordner sind im pädagogischen Netz noch offen; hier kommen von dort keine Wahlen an."), "Fehlende Wahlen ansehen", TeacherTarget.Collection,
                    inPedagogicalNetwork ? "Trotzdem zurück ins Verwaltungsnetz" : "Wahlen selbst eintragen", inPedagogicalNetwork ? TeacherTarget.BringBack : TeacherTarget.MissingChoices);
            return deadline is { } end && end < today
                ? new(4, progress + $" Der Abgabetermin war am {end:dd.MM.yyyy}: Frist verlängern oder abschließend einsammeln.", "Kurswahlen einsammeln", TeacherTarget.Collection)
                : new(4, progress + (deadline is { } until ? $" Der Abgabetermin ist am {until:dd.MM.yyyy}." : " Es ist kein Abgabetermin eingetragen."), "Kurswahlen einsammeln", TeacherTarget.Collection);
        }
        if (s.Unfinished > 0)
        {
            // Everybody saved something, but not everybody is finished. Never call that „alle Kurswahlen sind da“.
            var one = s.Unfinished == 1;
            var who = one ? "Alle haben etwas gespeichert, aber eine Person ist mit ihrer Wahl noch nicht fertig."
                : $"Alle haben etwas gespeichert, aber {s.Unfinished} Personen sind mit ihrer Wahl noch nicht fertig.";
            if (s.Collected > 0)
            {
                who += (one ? " Der Ordner wurde" : " Diese Ordner wurden") + " nicht geräumt; dort kann weiter gewählt werden.";
                return inPedagogicalNetwork
                    ? new(4, who, "Nicht fertige Wahlen ansehen", TeacherTarget.Violations, "Trotzdem zurück ins Verwaltungsnetz", TeacherTarget.BringBack)
                    : new(4, who, "Wahlen selbst ergänzen", TeacherTarget.Violations, "Weiter zur Kursplanung", TeacherTarget.Planning);
            }
            if (!foldersReachable)
                return new(4, who + " Eingesammelt wird im pädagogischen Netz. Ändern Sie hier noch nichts: Der nächste Stand von dort ersetzt diesen.", "Nicht fertige Wahlen ansehen", TeacherTarget.Violations,
                    "Stand ist zurück: Transportdatei öffnen", TeacherTarget.OpenTransfer);
            var when = deadline is not { } day ? " Es ist kein Abgabetermin eingetragen."
                : day < today ? $" Der Abgabetermin war am {day:dd.MM.yyyy}: Frist verlängern oder abschließend einsammeln. Ordner mit nicht fertigen Wahlen bleiben dabei stehen."
                : $" Der Abgabetermin ist am {day:dd.MM.yyyy}.";
            return new(4, who + when, "Nicht fertige Wahlen ansehen", TeacherTarget.Violations, "Kurswahlen einsammeln", TeacherTarget.Collection);
        }
        var foldersOpen = s.Collected == 0 && s.DeliveredOnce > 0;
        // Until the deadline pupils may still change a stored choice, so clearing the folders must not be suggested yet.
        if (foldersOpen && deadline is { } last && last >= today)
            return foldersReachable
                ? new(4, $"Von allen Personen liegt eine Kurswahl vor. Bis zum Abgabetermin am {last:dd.MM.yyyy} können die Schüler sie noch ändern; sammeln Sie erst danach abschließend ein.",
                    "Stand der Wahlen ansehen", TeacherTarget.Collection, "Schon jetzt abschließend einsammeln", TeacherTarget.FinalCollection)
                : new(4, $"Von allen Personen liegt eine Kurswahl vor. Bis zum Abgabetermin am {last:dd.MM.yyyy} können die Schüler sie im pädagogischen Netz noch ändern. Ändern Sie hier noch nichts: Der nächste Stand von dort ersetzt diesen.",
                    "Stand der Wahlen ansehen", TeacherTarget.Collection, "Stand ist zurück: Transportdatei öffnen", TeacherTarget.OpenTransfer);
        if (inPedagogicalNetwork)
            return foldersOpen
                ? new(4, "Alle Kurswahlen sind da. Sammeln Sie jetzt abschließend ein; dabei werden die Schülerordner geräumt.", "Abschließend einsammeln", TeacherTarget.FinalCollection)
                : new(5, "Das Einsammeln ist abgeschlossen. Bringen Sie den Stand jetzt zurück ins Verwaltungsnetz.", "Stand zurückbringen", TeacherTarget.BringBack);
        if (s.MissingChoices > 0)
            return new(6, $"Für {(s.MissingChoices == 1 ? "eine Person" : $"{s.MissingChoices} Personen")} fehlt noch eine Kurswahl" + (s.Abroad > 0 ? " (z. B. Auslandsschüler)" : "")
                + ". Die Ordner sind geräumt oder nicht vorhanden; tragen Sie die Wahl selbst ein.", "Fehlende Wahlen eintragen", TeacherTarget.MissingChoices);
        // Only the advisers know whether somebody already cleared the folders another way, so it stays an offer.
        var (second, target) = foldersOpen && foldersReachable && s.Reselections == 0
            ? ("Schülerordner noch räumen", TeacherTarget.FinalCollection) : ("Weiter zur Kursplanung", TeacherTarget.Planning);
        if (s.Reselections > 0)
            return new(7, (s.Reselections == 1 ? "Eine Person muss" : $"{s.Reselections} Personen müssen") + " nachwählen. Bögen drucken, austeilen und die Rückgaben eintragen.", "Nachwahlen bearbeiten", TeacherTarget.Reselections,
                "Weiter zur Kursplanung", TeacherTarget.Planning);
        if (s.Violations > 0)
            return new(6, $"Alle Kurswahlen liegen vor. {(s.Violations == 1 ? "Eine Wahl verletzt" : $"{s.Violations} Wahlen verletzen")} noch eine Regel.", "Regelverletzungen klären", TeacherTarget.Violations, second, target);
        if (s.Reviews > 0)
            return new(6, $"Alle Kurswahlen liegen vor. Bei {(s.Reviews == 1 ? "einer Person" : $"{s.Reviews} Personen")} ist noch etwas fachlich zu klären.", "Kurswahlen prüfen", TeacherTarget.Results, second, target);
        return new(7, "Alle Kurswahlen liegen vor und haben keine offenen Punkte. Planen Sie jetzt die Kurse; danach folgt ASV.", "Weiter zur Kursplanung", TeacherTarget.Planning, "Weiter zum ASV-Abgleich", TeacherTarget.Asv);
    }
}
