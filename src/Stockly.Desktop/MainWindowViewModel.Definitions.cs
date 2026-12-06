using Stockly.Application;
using Stockly.Domain;
namespace Stockly.Desktop;

public partial class MainWindowViewModel
{
    private DefinitionEditorViewModel? categoryEditor, childCategoryEditor, locationEditor, childLocationEditor, attributeEditor;
    public DefinitionEditorViewModel CategoryEditor => categoryEditor ??= MakeEditor("Kategoriler", "Kategori", 0, false);
    public DefinitionEditorViewModel ChildCategoryEditor => childCategoryEditor ??= MakeEditor("Alt kategoriler", "Alt kategori", 0, true);
    public DefinitionEditorViewModel LocationEditor => locationEditor ??= MakeEditor("Lokasyonlar", "Lokasyon", 1, false);
    public DefinitionEditorViewModel ChildLocationEditor => childLocationEditor ??= MakeEditor("Alt lokasyonlar", "Alt lokasyon", 1, true);
    public DefinitionEditorViewModel AttributeEditor => attributeEditor ??= MakeEditor("Nitelikler", "Nitelik", 2, false);
    private DefinitionEditorViewModel MakeEditor(string title, string singular, int kind, bool child) => new()
    {
        Title = title, Singular = singular, RequiresParent = child, Confirm = message => ConfirmAsync(message),
        SaveRecord = async (id, name, parent) =>
        {
            IsBusy = true;
            try
            {
                if (kind == 0) { if (id.HasValue) await store.UpdateCategoryAsync(id.Value, name, parent); else await store.CreateCategoryAsync(name, parent); }
                else if (kind == 1) { if (id.HasValue) await store.UpdateLocationAsync(id.Value, name, parent); else await store.CreateLocationAsync(name, parent); }
                else { if (id.HasValue) await store.RenameAttributeAsync(id.Value, name); else await store.CreateAttributeAsync(name); }
                await RefreshAsync(default);
            }
            finally { IsBusy = false; }
        },
        DeleteRecord = async id =>
        {
            IsBusy = true;
            try
            {
                if (kind == 0) await store.DeleteCategoryAsync(id);
                else if (kind == 1) await store.DeleteLocationAsync(id);
                else await store.DeleteAttributeAsync(id);
                await RefreshAsync(default);
            }
            finally { IsBusy = false; }
        }
    };
    private void RefreshDefinitionEditors(InventorySnapshot state)
    {
        var categories = state.Categories.Select(x => new DefinitionItem(x.Id, x.Name, x.ParentId, CategoryPath(x.Id))).ToList();
        var locations = state.Locations.Where(x => x.Id != Location.UnspecifiedId).Select(x => new DefinitionItem(x.Id, x.Name, x.ParentId, LocationPath(x.Id))).ToList();
        CategoryEditor.SetItems(categories); ChildCategoryEditor.SetItems(categories);
        LocationEditor.SetItems(locations); ChildLocationEditor.SetItems(locations);
        AttributeEditor.SetItems(state.Attributes.Select(x => new DefinitionItem(x.Id, x.Name, null, x.Name)).ToList());
    }
}
