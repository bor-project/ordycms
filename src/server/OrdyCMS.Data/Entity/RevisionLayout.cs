using System;
using System.Collections.Generic;

namespace OrdyCMS.Data.Entity;

public partial class RevisionLayout
{
    public long Id { get; set; }

    public long ContentRevisionId { get; set; }

    public long RootNodeId { get; set; }

    public string? SharedType { get; set; }

    public string? Name { get; set; }

    public virtual ContentRevision ContentRevision { get; set; } = null!;

    public virtual DesignNode RootNode { get; set; } = null!;
}
