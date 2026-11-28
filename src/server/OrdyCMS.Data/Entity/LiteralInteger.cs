using System;
using System.Collections.Generic;

namespace OrdyCMS.Data.Entity;

public partial class LiteralInteger
{
    public long Id { get; set; }

    public long LiteralValueId { get; set; }

    public long Value { get; set; }

    public virtual LiteralValue LiteralValue { get; set; } = null!;
}
