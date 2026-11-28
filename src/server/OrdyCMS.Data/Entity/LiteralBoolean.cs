using System;
using System.Collections.Generic;

namespace OrdyCMS.Data.Entity;

public partial class LiteralBoolean
{
    public long Id { get; set; }

    public long LiteralValueId { get; set; }

    public bool Value { get; set; }

    public virtual LiteralValue LiteralValue { get; set; } = null!;
}
