using System;
using System.Collections.Generic;

namespace OrdyCMS.Data.Entity;

public partial class DesignNode
{
    public long Id { get; set; }

    public byte[] Digest { get; set; } = null!;

    public string Kind { get; set; } = null!;

    public int Height { get; set; }

    public int ChildCount { get; set; }

    public string? TextValue { get; set; }

    public long? NumberValue { get; set; }

    public bool? BooleanValue { get; set; }

    public long? DataValueId { get; set; }

    public long? SourceRevisionId { get; set; }

    public virtual DataValue? DataValue { get; set; }

    public virtual ICollection<DesignEdge> DesignEdgeChildren { get; set; } = new List<DesignEdge>();

    public virtual ICollection<DesignEdge> DesignEdgeParents { get; set; } = new List<DesignEdge>();

    public virtual ICollection<ModelDesign> ModelDesigns { get; set; } = new List<ModelDesign>();

    public virtual ICollection<RevisionLayout> RevisionLayouts { get; set; } = new List<RevisionLayout>();

    public virtual ContentRevision? SourceRevision { get; set; }
}
