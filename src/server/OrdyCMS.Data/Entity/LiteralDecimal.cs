using System;
using System.Collections.Generic;

namespace OrdyCMS.Data.Entity;

public partial class LiteralDecimal
{
    public long Id { get; set; }

    public long LiteralValueId { get; set; }

    public decimal Value { get; set; }

    public virtual LiteralValue LiteralValue { get; set; } = null!;
}
