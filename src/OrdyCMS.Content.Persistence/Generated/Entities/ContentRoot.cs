using System;
using System.Collections.Generic;

namespace OrdyCMS.Content.Persistence.Generated.Entities;

public partial class ContentRoot
{
    public Guid ContentItemId { get; set; }

    public Guid RootValueId { get; set; }

    public virtual ContentItem ContentItem { get; set; } = null!;

    public virtual DataValue RootValue { get; set; } = null!;
}
