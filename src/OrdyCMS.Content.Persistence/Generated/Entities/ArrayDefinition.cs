using System;
using System.Collections.Generic;

namespace OrdyCMS.Content.Persistence.Generated.Entities;

public partial class ArrayDefinition
{
    public Guid TypeDefinitionId { get; set; }

    public Guid ItemTypeId { get; set; }

    public virtual TypeDefinition ItemType { get; set; } = null!;

    public virtual TypeDefinition TypeDefinition { get; set; } = null!;
}
