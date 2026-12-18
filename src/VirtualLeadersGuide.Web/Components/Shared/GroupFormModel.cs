using System.ComponentModel.DataAnnotations;
using VirtualLeadersGuide.Contracts;

namespace VirtualLeadersGuide.Web.Components.Shared;

/// <summary>The new-Group field, as bound by <c>GroupList</c>.</summary>
public sealed class GroupFormModel
{
    /// <summary>The Group's display name; required.</summary>
    [Required(ErrorMessage = "Enter a name.")]
    [StringLength(GroupLimits.NameMaxLength, ErrorMessage = "Name can't be longer than {1} characters.")]
    public string? Name { get; set; }
}
