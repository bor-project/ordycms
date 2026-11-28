using System;
using System.Collections.Generic;

namespace OrdyCMS.Data.Entity;

public partial class ArrayDefinition
{
    public long Id { get; set; }

    public long TypeDefinitionId { get; set; }

    public long ItemTypeId { get; set; }

    public virtual TypeDefinition ItemType { get; set; } = null!;

    public virtual TypeDefinition TypeDefinition { get; set; } = null!;
}
