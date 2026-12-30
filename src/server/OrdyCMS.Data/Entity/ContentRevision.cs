using System;
using System.Collections.Generic;

namespace OrdyCMS.Data.Entity;

public partial class ContentRevision
{
    public long Id { get; set; }

    public long ContentItemId { get; set; }

    public long ModelVersionId { get; set; }

    public long TypeDefinitionId { get; set; }

    public long Version { get; set; }

    public DateTime CreatedAt { get; set; }

    public long CreatedTransactionId { get; set; }

    public virtual ICollection<ContentActivation> ContentActivations { get; set; } = new List<ContentActivation>();

    public virtual ContentItem ContentItem { get; set; } = null!;

    public virtual ContentRoot? ContentRoot { get; set; }

    public virtual ICollection<DataValue> DataValues { get; set; } = new List<DataValue>();

    public virtual ICollection<DesignNode> DesignNodes { get; set; } = new List<DesignNode>();

    public virtual ModelVersion ModelVersion { get; set; } = null!;

    public virtual RevisionLayout? RevisionLayout { get; set; }

    public virtual StaticInstance? StaticInstance { get; set; }

    public virtual TypeDefinition TypeDefinition { get; set; } = null!;
}
