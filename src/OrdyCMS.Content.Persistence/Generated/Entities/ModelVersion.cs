using System;
using System.Collections.Generic;

namespace OrdyCMS.Content.Persistence.Generated.Entities;

public partial class ModelVersion
{
    public Guid Id { get; set; }

    public string Code { get; set; } = null!;

    public int Version { get; set; }

    public bool IsPublished { get; set; }

    public long Revision { get; set; }

    public virtual ICollection<TypeDefinition> TypeDefinitions { get; set; } = new List<TypeDefinition>();
}
