using System;
using System.Collections.Generic;

namespace OrdyCMS.Data.Entity;

public partial class ModelVersion
{
    public long Id { get; set; }

    public long ModelDefinitionId { get; set; }

    public long Version { get; set; }

    public DateTime CreatedAt { get; set; }

    public long CreatedTransactionId { get; set; }

    public virtual ICollection<ContentRevision> ContentRevisions { get; set; } = new List<ContentRevision>();

    public virtual ICollection<ModelActivation> ModelActivations { get; set; } = new List<ModelActivation>();

    public virtual ModelDefinition ModelDefinition { get; set; } = null!;

    public virtual ModelDesign? ModelDesign { get; set; }

    public virtual ICollection<ModelType> ModelTypes { get; set; } = new List<ModelType>();

    public virtual ICollection<TypeDefinition> TypeDefinitions { get; set; } = new List<TypeDefinition>();
}
