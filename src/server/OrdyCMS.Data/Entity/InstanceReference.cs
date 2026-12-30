using System;
using System.Collections.Generic;

namespace OrdyCMS.Data.Entity;

public partial class InstanceReference
{
    public long Id { get; set; }

    public long DataValueId { get; set; }

    public long TargetContentItemId { get; set; }

    public virtual DataValue DataValue { get; set; } = null!;

    public virtual ContentItem TargetContentItem { get; set; } = null!;
}
