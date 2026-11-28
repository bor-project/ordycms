using System;
using System.Collections.Generic;

namespace OrdyCMS.Content.Persistence.Generated.Entities;

public partial class LiteralTimestamp
{
    public Guid LiteralValueId { get; set; }

    public DateTime Value { get; set; }

    public virtual LiteralValue LiteralValue { get; set; } = null!;
}
