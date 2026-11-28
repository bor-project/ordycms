using System;
using System.Collections.Generic;

namespace OrdyCMS.Content.Persistence.Generated.Entities;

public partial class EnumerationItem
{
    public Guid Id { get; set; }

    public Guid TypeDefinitionId { get; set; }

    public Guid LiteralValueId { get; set; }

    public int Position { get; set; }

    public virtual LiteralValue LiteralValue { get; set; } = null!;

    public virtual TypeEnumeration TypeDefinition { get; set; } = null!;
}
