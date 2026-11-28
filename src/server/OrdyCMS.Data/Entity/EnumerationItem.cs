using System;
using System.Collections.Generic;

namespace OrdyCMS.Data.Entity;

public partial class EnumerationItem
{
    public long Id { get; set; }

    public long TypeDefinitionId { get; set; }

    public long LiteralValueId { get; set; }

    public int Position { get; set; }

    public virtual LiteralValue LiteralValue { get; set; } = null!;

    public virtual TypeEnumeration TypeDefinition { get; set; } = null!;
}
