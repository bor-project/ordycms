using System;
using System.Collections.Generic;

namespace OrdyCMS.Content.Persistence.Generated.Entities;

public partial class LiteralInteger
{
    public Guid LiteralValueId { get; set; }

    public long Value { get; set; }

    public virtual LiteralValue LiteralValue { get; set; } = null!;
}
