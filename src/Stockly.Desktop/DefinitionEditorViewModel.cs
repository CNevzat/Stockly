using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Stockly.Desktop;

public sealed record DefinitionItem(Guid Id, string Name, Guid? ParentId, string Path)
{
    public override string ToString() => Name;
}

public partial class DefinitionEditorViewModel : ObservableObject
{
    private IReadOnlyList<DefinitionItem> all = [];
    public required string Title { get; init; }
    public required string Singular { get; init; }
    public bool RequiresParent { get; init; }
    public required Func<Guid?, string, Guid?, Task> SaveRecord { get; init; }
    public required Func<Guid, Task> DeleteRecord { get; init; }
    public required Func<string, Task<bool>> Confirm { get; init; }
    public ObservableCollection<DefinitionItem> Items { get; } = [];
    public ObservableCollection<Choice> Parents { get; } = [];
    [ObservableProperty] private Choice? parent;
    [ObservableProperty] private DefinitionItem? selected;
    [ObservableProperty] private string name = "";
    [ObservableProperty] private bool isEditing;
    [ObservableProperty] private bool isBusy;
    [ObservableProperty] private string message = "";
    private Guid? editingId;
    public bool CanAdd => !RequiresParent || Parent?.Id is not null;
    public bool CanSelectParent => !IsEditing;
    public bool CanStartAdding => CanAdd && !IsEditing;
    public string ParentLabel => Singular.Contains("kategori", StringComparison.OrdinalIgnoreCase) ? "Üst kategori" : "Üst lokasyon";
    public string ParentPrompt => ParentLabel + " seçin";
    public bool HasUnsavedChanges => IsEditing && Name != (editingId.HasValue ? all.FirstOrDefault(x => x.Id == editingId)?.Name ?? "" : "");
    public bool HasSelection => Selected is not null;
    public bool IsEmpty => Items.Count == 0;
    public string SaveLabel => editingId.HasValue ? "Güncelle" : "Kaydet";
    private int page = 1;
    private int total;
    public string PageSummary => $"{total} kayıt • Sayfa {page} / {Math.Max(1, (total + 19) / 20)}";
    public bool CanPrevious => page > 1 && !IsEditing;
    public bool CanNext => page * 20 < total && !IsEditing;
    [RelayCommand] private void Previous() { if (CanPrevious) { page--; RebuildList(); } }
    [RelayCommand] private void Next() { if (CanNext) { page++; RebuildList(); } }
    public string AddLabel => Singular + " ekle";
    public string EditorTitle => editingId.HasValue ? Singular + " düzenle" : "Yeni " + Singular.ToLowerInvariant();
    public string EmptyMessage => RequiresParent && !CanAdd ? ParentLabel + " oluşturun ve seçin." : "Henüz kayıt yok. Ekle düğmesiyle başlayın.";
    partial void OnParentChanged(Choice? value) { Selected = null; page = 1; RebuildList(); OnPropertyChanged(nameof(CanAdd)); OnPropertyChanged(nameof(CanStartAdding)); OnPropertyChanged(nameof(EmptyMessage)); }
    partial void OnSelectedChanged(DefinitionItem? value) => OnPropertyChanged(nameof(HasSelection));
    partial void OnIsEditingChanged(bool value) { OnPropertyChanged(nameof(CanSelectParent)); OnPropertyChanged(nameof(CanStartAdding)); OnPropertyChanged(nameof(CanPrevious)); OnPropertyChanged(nameof(CanNext)); OnPropertyChanged(nameof(SaveLabel)); }
    public void SetItems(IReadOnlyList<DefinitionItem> items)
    {
        var parentId = Parent?.Id; var selectedId = Selected?.Id;
        all = items;
        Parents.Clear(); foreach (var node in items.OrderBy(x => x.Path)) Parents.Add(new(node.Id, node.Path));
        Parent = Parents.FirstOrDefault(x => x.Id == parentId);
        RebuildList(); Selected = Items.FirstOrDefault(x => x.Id == selectedId);
        OnPropertyChanged(nameof(CanAdd)); OnPropertyChanged(nameof(CanStartAdding)); OnPropertyChanged(nameof(EmptyMessage));
    }
    private void RebuildList()
    {
        Items.Clear();
        var matches = all.Where(x => RequiresParent ? Parent?.Id is Guid id && x.ParentId == id : x.ParentId is null).OrderBy(x => x.Name).ToArray();
        total = matches.Length; page = Math.Clamp(page, 1, Math.Max(1, (total + 19) / 20));
        foreach (var item in matches.Skip((page - 1) * 20).Take(20)) Items.Add(item);
        OnPropertyChanged(nameof(PageSummary)); OnPropertyChanged(nameof(CanPrevious)); OnPropertyChanged(nameof(CanNext));
        OnPropertyChanged(nameof(IsEmpty));
    }
    [RelayCommand] private void Add()
    {
        if (IsEditing) return;
        if (!CanAdd) { Message = "Alt kayıt için önce üst kayıt seçin."; return; }
        editingId = null; Name = ""; Message = ""; IsEditing = true; OnPropertyChanged(nameof(EditorTitle));
    }
    [RelayCommand] private void Edit()
    {
        if (Selected is null) return;
        editingId = Selected.Id; Name = Selected.Name; Message = ""; IsEditing = true; OnPropertyChanged(nameof(EditorTitle));
    }
    [RelayCommand] private void Cancel() { IsEditing = false; Name = ""; editingId = null; Message = ""; }
    [RelayCommand] private async Task SaveAsync()
    {
        if (IsBusy || !IsEditing) return;
        if (!CanAdd) { Message = "Üst kayıt seçilmelidir."; return; }
        if (string.IsNullOrWhiteSpace(Name)) { Message = "Ad alanı zorunludur."; return; }
        IsBusy = true;
        try { await SaveRecord(editingId, Name.Trim(), RequiresParent ? Parent!.Id : null); Cancel(); Message = "Kaydedildi."; }
        catch (ArgumentException e) { Message = e.Message; }
        catch (Exception e) { Serilog.Log.Error(e, "Tanım kaydedilemedi"); Message = "Kayıt kaydedilemedi. Tekrar deneyin."; }
        finally { IsBusy = false; }
    }
    [RelayCommand] private async Task DeleteAsync()
    {
        if (Selected is null || IsBusy || !await Confirm($"“{Selected.Name}” silinsin mi?")) return;
        IsBusy = true;
        try { await DeleteRecord(Selected.Id); Message = "Kayıt silindi."; }
        catch (ArgumentException e) { Message = e.Message; }
        catch (Exception e) { Serilog.Log.Error(e, "Tanım silinemedi"); Message = "Kayıt silinemedi. Tekrar deneyin."; }
        finally { IsBusy = false; }
    }
}
