using System;
using System.Collections.Generic;

namespace OrdyCMS.Data.Entity;

public partial class ContentRemoval
{
    public long Id { get; set; }

    public long ContentItemId { get; set; }

    public DateTime CreatedAt { get; set; }

    public virtual ContentItem ContentItem { get; set; } = null!;
}
