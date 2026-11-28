using System;
using System.Collections.Generic;

namespace OrdyCMS.Data.Entity;

public partial class ContentRoot
{
    public long Id { get; set; }

    public long ContentRevisionId { get; set; }

    public long RootValueId { get; set; }

    public virtual ContentRevision ContentRevision { get; set; } = null!;

    public virtual DataValue RootValue { get; set; } = null!;
}
