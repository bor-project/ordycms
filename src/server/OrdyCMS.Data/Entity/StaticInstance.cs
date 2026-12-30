using System;
using System.Collections.Generic;

namespace OrdyCMS.Data.Entity;

public partial class StaticInstance
{
    public long Id { get; set; }

    public long ContentRevisionId { get; set; }

    public virtual ContentRevision ContentRevision { get; set; } = null!;
}
