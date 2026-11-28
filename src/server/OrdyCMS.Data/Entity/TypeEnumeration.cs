using System;
using System.Collections.Generic;

namespace OrdyCMS.Data.Entity;

public partial class TypeEnumeration
{
    public long Id { get; set; }

    public long TypeDefinitionId { get; set; }

    public virtual ICollection<EnumerationItem> EnumerationItems { get; set; } = new List<EnumerationItem>();

    public virtual TypeDefinition TypeDefinition { get; set; } = null!;
}
