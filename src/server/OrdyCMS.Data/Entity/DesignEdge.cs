using System;
using System.Collections.Generic;

namespace OrdyCMS.Data.Entity;

public partial class DesignEdge
{
    public long Id { get; set; }

    public long ParentId { get; set; }

    public int Position { get; set; }

    public string? MemberName { get; set; }

    public long ChildId { get; set; }

    public virtual DesignNode Child { get; set; } = null!;

    public virtual DesignNode Parent { get; set; } = null!;
}
