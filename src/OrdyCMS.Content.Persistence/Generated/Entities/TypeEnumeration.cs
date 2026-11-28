using System;
using System.Collections.Generic;

namespace OrdyCMS.Content.Persistence.Generated.Entities;

public partial class TypeEnumeration
{
    public Guid TypeDefinitionId { get; set; }

    public virtual ICollection<EnumerationItem> EnumerationItems { get; set; } = new List<EnumerationItem>();

    public virtual TypeDefinition TypeDefinition { get; set; } = null!;
}
