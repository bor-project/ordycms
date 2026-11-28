using System;
using System.Collections.Generic;

namespace OrdyCMS.Data.Entity;

public partial class ModelType
{
    public long Id { get; set; }

    public long ModelVersionId { get; set; }

    public long TypeDefinitionId { get; set; }

    public virtual ModelVersion ModelVersion { get; set; } = null!;

    public virtual TypeDefinition TypeDefinition { get; set; } = null!;
}
