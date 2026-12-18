using System.ComponentModel.DataAnnotations;

namespace VirtualLeadersGuide.Web.Components.Shared;

/// <summary>The new-Group field, as bound by <c>GroupList</c>.</summary>
public sealed class GroupFormModel
{
    /// <summary>The most characters a Group's Name may hold; matches Api's own limit.</summary>
    public const int NameMaxLength = 50;

    /// <summary>The Group's display name; required.</summary>
    [Required(ErrorMessage = "Enter a name.")]
    [StringLength(NameMaxLength, ErrorMessage = "Name can't be longer than {1} characters.")]
    public string? Name { get; set; }
}
