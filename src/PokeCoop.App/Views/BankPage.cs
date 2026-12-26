using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using PokeCoop.App.Controls;
using PokeCoop.App.Services;
using PokeCoop.Bank;
namespace PokeCoop.App.Views;

/// <summary>Banque : à gauche une sauvegarde, à droite les boîtes communes. On prend un Pokémon d'un clic, on le pose d'un autre.</summary>
public sealed class BankPage : Page
{
    public override string Menu => "banque";
    public override string Hint => "Clique sur un Pokémon pour le prendre, puis sur une case pour le poser. Rien n'est écrit avant « Enregistrer ».";
    PokemonBank? _bank; BankTransaction? _tx; SaveSession? _save; World? _world; int _bankBox, _saveBox = -1; SlotRef? _held; string? _error;

    static readonly Dictionary<string, string> TypeColors = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Normal"] = "#8A8A78", ["Feu"] = "#D8632E", ["Fire"] = "#D8632E", ["Eau"] = "#3F7FDB", ["Water"] = "#3F7FDB", ["Plante"] = "#4FA046", ["Grass"] = "#4FA046", ["Électrik"] = "#C9A21A", ["Electric"] = "#C9A21A", ["Glace"] = "#55AFAF", ["Ice"] = "#55AFAF",
        ["Combat"] = "#A53A2C", ["Fighting"] = "#A53A2C", ["Poison"] = "#8A3F96", ["Sol"] = "#A98540", ["Ground"] = "#A98540", ["Vol"] = "#7A7FD0", ["Flying"] = "#7A7FD0", ["Psy"] = "#CC4A78", ["Psychic"] = "#CC4A78", ["Insecte"] = "#7F9220", ["Bug"] = "#7F9220",
        ["Roche"] = "#8F7F35", ["Rock"] = "#8F7F35", ["Spectre"] = "#5E4A84", ["Ghost"] = "#5E4A84", ["Dragon"] = "#5A34C4", ["Ténèbres"] = "#4F4038", ["Dark"] = "#4F4038", ["Acier"] = "#7D7D98", ["Steel"] = "#7D7D98",
    };
    void Open()
    {
        if (_bank != null || _error != null) return;
        try { _bank = new(AppState.BankDir); if (_bank.RecoveryReport is { } r) MainWindow.Current.Toast(r); _tx = new(_bank); } catch (Exception e) { AppState.Log("[banque] " + e); _error = e.Message; }
    }
    public override void Refresh()
    {
        Open(); if (_bank == null || _tx == null) { Content = Ui.Panel("Banque", "boite", Ui.T("La banque ne peut pas s'ouvrir : " + _error, 20, Ui.Red, true), pad: new(16)); return; }
        var w = MainWindow.Current;
        // ---- Sauvegarde
        FrameworkElement left;
        if (_save == null) left = Ui.V(10, Ui.T("Choisis une partie pour déplacer ses Pokémon vers la banque, ou l'inverse.", 20, wrap: true), Ui.Btn("Ouvrir une partie", OpenSave, null, "Main", "jeux"));
        else
        {
            int n = _save.Boxes.Count; var name = _saveBox < 0 ? "Équipe" : _save.Boxes[_saveBox].Name; int size = _saveBox < 0 ? 6 : _save.Boxes[_saveBox].Slots.Count;
            left = Ui.G("Auto,Auto,*", "", Ui.Btn($"{_world?.Name} — {_save.TrainerName}", OpenSave, "Changer de partie.", size: 17).At(0), Nav(name, () => { _saveBox = _saveBox < 0 ? n - 1 : _saveBox - 1; Refresh(); }, () => { _saveBox = _saveBox == n - 1 ? -1 : _saveBox + 1; Refresh(); }, null).At(1),
                Cells(size, _saveBox < 0 ? 2 : 5, i => _saveBox < 0 ? SlotRef.Party(_save, i) : SlotRef.Pc(_save, _saveBox, i)).At(2));
        }
        // ---- Banque
        var right = Ui.G("Auto,*", "", Nav(_bank.GetBox(_bankBox).Name, () => { _bankBox = (_bankBox + _bank.BoxCount - 1) % _bank.BoxCount; Refresh(); }, () => { _bankBox = (_bankBox + 1) % _bank.BoxCount; Refresh(); }, async () =>
        {
            if (_tx.HasChanges) { w.Toast("Enregistre ou annule d'abord tes déplacements.", NoticeKind.Warn); return; }
            var t = await w.Prompt("Nom de la boîte", "", _bank.GetBox(_bankBox).Name, max: 24); if (!string.IsNullOrWhiteSpace(t)) { _bank.RenameBox(_bankBox, t.Trim()); _tx = _save == null ? new(_bank) : new(_bank, _save); Refresh(); }
        }).At(0), Cells(PokemonBank.SlotsPerBox, 6, i => SlotRef.Bank(_bankBox, i)).At(1));
        var held = _held is { } h && _tx.Get(h) is { } hm ? hm : null;
        var bar = Ui.H(0, Ui.Btn("Enregistrer", Commit, "Écrit les déplacements dans la sauvegarde et la banque. Une copie est gardée avant.", "Main", "note", 18), Ui.Btn("Annuler", () => { _held = null; _tx.Undo(); Refresh(); }, "Défait le dernier déplacement.", size: 18), Ui.Btn("Refaire", () => { _tx.Redo(); Refresh(); }, null, size: 18), Ui.Btn("Historique", History, "Revient à un état précédent de la banque et des sauvegardes.", size: 18), held == null ? null : Ui.Btn("Fiche", () => Details(held), "Statistiques, attaques et export Showdown.", size: 18), _held is { IsBank: true } gift && held != null ? Ui.Btn("Envoyer", () => Send(gift, held), "Donne ce Pokémon à un ami avec un code à lui coller.", size: 18) : null, held == null ? Ui.Btn("Recevoir", Receive, "Colle le code envoyé par un ami.", size: 18) : null);
        ((Button)bar.Children[0]).IsEnabled = _tx.HasChanges; ((Button)bar.Children[1]).IsEnabled = _tx.CanUndo; ((Button)bar.Children[2]).IsEnabled = _tx.CanRedo;
        Content = Ui.G("*,Auto", "*,1.25*", Ui.Panel(_save == null ? "Partie" : _save.Game, "jeux", left, _save?.IsReadOnly == true ? Ui.T("LECTURE SEULE", 15, Ui.Red) : null).At(0, 0), Ui.Panel("Banque", "boite", right, held == null ? null : Ui.T("EN MAIN : " + Label(held), 16, Ui.Yellow)).M(12).At(0, 1), Ui.Frame(bar, pad: new(4)).M(0, 10).At(1, 0, 1, 2));
    }
    static FrameworkElement Nav(string t, Action prev, Action next, Func<Task>? rename) => Ui.G("", "Auto,*,Auto", Ui.Btn("◄", prev, "Boîte précédente.", size: 17).Name("Boîte précédente").At(0, 0), (rename == null ? (UIElement)Ui.T(t, 20, align: TextAlignment.Center) : Ui.Btn(t, rename, "Renommer cette boîte.", "Line")).At(0, 1), Ui.Btn("►", next, "Boîte suivante.", size: 17).Name("Boîte suivante").At(0, 2));
    static string Label(BankMon m) => m.IsEgg ? "Œuf" : m.Nickname != "" ? m.Nickname : m.SpeciesName;

    UIElement Cells(int count, int cols, Func<int, SlotRef> at)
    {
        var g = new UniformGrid { Columns = cols, VerticalAlignment = VerticalAlignment.Top };
        for (int i = 0; i < count; i++)
        {
            var r = at(i); var m = _tx!.Get(r); Button b;
            if (m == null) b = Ui.Btn(new Border(), () => Click(r), _held == null ? "Case vide." : "Poser ici.");
            else { var c = Ui.Hex(m.Types.Count > 0 && TypeColors.TryGetValue(m.Types[0], out var hex) ? hex : "#4A5878"); b = Ui.Btn(Ui.V(0, Ui.T((m.Shiny ? "★" : "") + Label(m), 15, align: TextAlignment.Center), Ui.T(m.IsEgg ? "" : "N." + m.Level, 12, Ui.Muted, align: TextAlignment.Center)), () => Click(r), $"{Label(m)} — {m.SpeciesName}, niveau {m.Level}, {string.Join(" / ", m.Types)}. {m.Nature}, {m.Ability}.{(m.HeldItem > 0 ? " Tient : " + m.HeldItemName + "." : "")} Vient de {m.OriginGame}."); b.Background = c; }
            b.Margin = new(3); b.Padding = new(2, 1, 2, 1); b.Height = 46; b.HorizontalContentAlignment = HorizontalAlignment.Stretch; if (_held == r) b.Tag = "on"; g.Children.Add(b.Name(m == null ? $"Case vide {i + 1}" : $"{Label(m)}, niveau {m.Level}"));
        }
        return Ui.Scroll(g);
    }
    void Click(SlotRef r)
    {
        if (_held is not { } from) { if (_tx!.Get(r) != null) { _held = r; Refresh(); } return; }
        if (from == r) { _held = null; Refresh(); return; }
        var swap = _tx!.Get(r) != null; var res = swap ? _tx.Swap(from, r) : _tx.Move(from, r);
        if (!res.Success) MainWindow.Current.Toast(res.Error ?? "Déplacement impossible.", NoticeKind.Warn); else { _held = null; foreach (var x in res.Warnings) MainWindow.Current.Toast(x, NoticeKind.Warn); }
        Refresh();
    }
    async Task OpenSave()
    {
        if (_tx!.HasChanges) { MainWindow.Current.Toast("Enregistre ou annule d'abord tes déplacements.", NoticeKind.Warn); return; }
        var l = Worlds.All().Where(x => x.HasOwnSave && File.Exists(x.Saves.SavPath)).ToList(); if (l.Count == 0) { await MainWindow.Current.Ask("Quel monde ouvrir ?", "Aucun monde n'a encore de sauvegarde. Sauvegarde une fois dans le jeu, puis reviens.", "D'accord"); return; }
        var k = await MainWindow.Current.Pick("Quel monde ouvrir ?", [.. l.Select(x => x.Name == x.Game.Title ? $"{x.Name}  ({x.Game.SystemName})" : $"{x.Name}  ({x.Game.Title})")], -1, "Seuls les mondes déjà sauvegardés apparaissent."); if (k < 0) return; var g = l[k].Game;
        try { _save = SaveSession.Open(l[k].Saves.SavPath, g.Randomized ? $"randomisé:{g.Seed:X}" : null); _world = l[k]; _saveBox = -1; _held = null; _tx = new(_bank!, _save); if (_save.IsReadOnly) MainWindow.Current.Toast("Lecture seule : " + _save.ReadOnlyReason, NoticeKind.Warn); }
        catch (Exception e) when (e is BankException or IOException or InvalidDataException) { MainWindow.Current.Toast(e.Message, NoticeKind.Bad); }
        Refresh();
    }
    void Commit()
    {
        var r = _tx!.Commit(); _held = null; if (r.Success) MainWindow.Current.Toast("Déplacements enregistrés.", NoticeKind.Good); else MainWindow.Current.Toast(r.Error ?? "Écriture impossible.", NoticeKind.Bad); Refresh();
    }
    async Task Send(SlotRef r, BankMon m)
    {
        var w = MainWindow.Current; if (_tx!.HasChanges) { w.Toast("Enregistre ou annule d'abord tes déplacements.", NoticeKind.Warn); return; }
        if (await w.Ask($"Envoyer {Label(m)} ?", "Il quitte ta banque tout de suite. Tu obtiens un code à coller à ton ami, qui le reçoit dans Banque puis « Recevoir ».\n\nPour annuler, reçois toi-même le code. Tous tes codes restent notés dans le fichier « envois.txt » de la banque.", "Annuler", "Envoyer") != 1) return;
        try
        {
            var code = _bank!.Send(r.Box, r.Slot); _held = null; _tx = _save == null ? new(_bank) : new(_bank, _save); Refresh();
            bool copied = false; try { AppState.Copy(code); copied = true; } catch (System.Runtime.InteropServices.COMException) { }
            await w.Prompt("Code du Pokémon", (copied ? "Le code est copié. " : "Copie ce code. ") + "Colle-le à ton ami.", code, "Fermer", 4000, true);
        }
        catch (Exception e) when (e is BankException or IOException) { w.Toast(e.Message, NoticeKind.Bad); Refresh(); }
    }
    async Task Receive()
    {
        var w = MainWindow.Current; if (_tx!.HasChanges) { w.Toast("Enregistre ou annule d'abord tes déplacements.", NoticeKind.Warn); return; }
        string clip = ""; try { clip = AppState.Paste() ?? ""; } catch (System.Runtime.InteropServices.COMException) { }
        var t = await w.Prompt("Recevoir un Pokémon", "Colle le code envoyé par ton ami.", clip.TrimStart().StartsWith("PKC1-") ? clip.Trim() : "", "Recevoir", 4000, true); if (string.IsNullOrWhiteSpace(t)) return;
        try { var (m, box) = _bank!.Receive(t, _bankBox); _bankBox = box; _tx = _save == null ? new(_bank) : new(_bank, _save); w.Toast($"{Label(m)} est arrivé dans ta banque.", NoticeKind.Good); }
        catch (Exception e) when (e is BankException or IOException) { w.Toast(e.Message, NoticeKind.Bad); }
        Refresh();
    }
    async Task History()
    {
        var w = MainWindow.Current; if (_tx!.HasChanges) { w.Toast("Enregistre ou annule d'abord tes déplacements.", NoticeKind.Warn); return; }
        var l = _bank!.History.OrderByDescending(h => h.Time).ToList(); if (l.Count == 0) { w.Toast("Aucun déplacement enregistré pour l'instant."); return; }
        var i = await w.Pick("Revenir avant…", l.Select(h => $"{h.Time.LocalDateTime:d MMM HH:mm} — {h.Description}").ToList(), -1, "Remet la banque et la sauvegarde comme avant ce déplacement. Les déplacements suivants sont annulés aussi."); if (i < 0) return;
        var r = _bank.Restore(l[i]); if (!r.Success && await w.Ask("La sauvegarde a changé depuis", (r.Error ?? "") + "\n\nForcer le retour effacera les progrès faits en jeu depuis.", "Annuler", "Forcer") == 1) r = _bank.Restore(l[i], true);
        if (r.Success) { w.Toast("Retour effectué.", NoticeKind.Good); _save = null; _tx = new(_bank); } Refresh();
    }
    static Task Details(BankMon m)
    {
        string[] n = ["PV", "Attaque", "Défense", "Att. Spé.", "Déf. Spé.", "Vitesse"]; var stats = new UniformGrid { Columns = 3 }; foreach (var t in new[] { "STAT", "IV", "EV" }) stats.Children.Add(Ui.T(t, 15, Ui.Muted)); for (int i = 0; i < 6 && i < m.IVs.Count; i++) { stats.Children.Add(Ui.T(n[i], 18)); stats.Children.Add(Ui.T(m.IVs[i].ToString(), 18)); stats.Children.Add(Ui.T(m.EVs[i].ToString(), 18)); }
        return MainWindow.Current.Sheet(Label(m), _ => Ui.V(10, Ui.T($"{m.SpeciesName} · niveau {m.Level} · {string.Join(" / ", m.Types)}{(m.Shiny ? " · ★ chromatique" : "")}", 20), Ui.T($"Nature {m.Nature} · Talent {m.Ability} · {(m.HeldItem > 0 ? "Tient " + m.HeldItemName : "Sans objet")}", 18, Ui.Muted), stats, Ui.T("Attaques : " + string.Join(", ", m.Moves.Where(x => x != "")), 18, wrap: true), Ui.Btn("Copier au format Showdown", () => { try { AppState.Copy(Mons.ExportShowdown(m)); MainWindow.Current.Toast("Copié.", NoticeKind.Good); } catch (BankException e) { MainWindow.Current.Toast(e.Message, NoticeKind.Bad); } })), 640);
    }
}
