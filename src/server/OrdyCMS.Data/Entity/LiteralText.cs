using System;
using System.Collections.Generic;

namespace OrdyCMS.Data.Entity;

public partial class LiteralText
{
    public long Id { get; set; }

    public long LiteralValueId { get; set; }

    public string Value { get; set; } = null!;

    public virtual LiteralValue LiteralValue { get; set; } = null!;
}
