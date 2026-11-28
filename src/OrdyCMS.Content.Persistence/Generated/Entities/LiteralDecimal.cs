using System;
using System.Collections.Generic;

namespace OrdyCMS.Content.Persistence.Generated.Entities;

public partial class LiteralDecimal
{
    public Guid LiteralValueId { get; set; }

    public decimal Value { get; set; }

    public virtual LiteralValue LiteralValue { get; set; } = null!;
}
