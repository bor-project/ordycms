using System;
using System.Collections.Generic;

namespace OrdyCMS.Data.Entity;

public partial class ModelActivation
{
    public long Id { get; set; }

    public long ModelDefinitionId { get; set; }

    public long? ModelVersionId { get; set; }

    public long Sequence { get; set; }

    public DateTime CreatedAt { get; set; }

    public virtual ModelDefinition ModelDefinition { get; set; } = null!;

    public virtual ModelVersion? ModelVersion { get; set; }
}
