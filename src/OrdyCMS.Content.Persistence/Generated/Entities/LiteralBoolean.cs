using System;
using System.Collections.Generic;

namespace OrdyCMS.Content.Persistence.Generated.Entities;

public partial class LiteralBoolean
{
    public Guid LiteralValueId { get; set; }

    public bool Value { get; set; }

    public virtual LiteralValue LiteralValue { get; set; } = null!;
}
