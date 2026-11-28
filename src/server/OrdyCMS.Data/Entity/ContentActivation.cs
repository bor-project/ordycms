using System;
using System.Collections.Generic;

namespace OrdyCMS.Data.Entity;

public partial class ContentActivation
{
    public long Id { get; set; }

    public long ContentItemId { get; set; }

    public long? ContentRevisionId { get; set; }

    public long Sequence { get; set; }

    public DateTime CreatedAt { get; set; }

    public virtual ContentItem ContentItem { get; set; } = null!;

    public virtual ContentRevision? ContentRevision { get; set; }
}
