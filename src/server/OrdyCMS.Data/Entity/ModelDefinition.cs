using System;
using System.Collections.Generic;

namespace OrdyCMS.Data.Entity;

public partial class ModelDefinition
{
    public long Id { get; set; }

    public string Code { get; set; } = null!;

    public Guid PublicId { get; set; }

    public virtual ICollection<ModelActivation> ModelActivations { get; set; } = new List<ModelActivation>();

    public virtual ICollection<ModelVersion> ModelVersions { get; set; } = new List<ModelVersion>();
}
