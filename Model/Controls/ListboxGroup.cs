namespace Model.Controls;

/// <summary>
/// Groups of texts and images in listbox.
/// </summary>
public class ListboxGroup
{
    public List<ListboxGroupElement> Elements { get; set; } = [];

    /// <summary>
    /// Enforce this height to all controls.
    /// </summary>
    public int? Height { get; set; } = null;
    public int? Width { get; set; } = null;

    /// <summary>
    /// Marks the row as a column-header row: clicking one of its cells asks the
    /// list's owner to sort by that column instead of selecting a data row.
    /// </summary>
    public bool IsHeader { get; set; } = false;
    
    public ListboxGroup() { }

    public ListboxGroup(string entry) 
    {
        Elements = [new ListboxGroupElement { Text = entry }];
    }
}
