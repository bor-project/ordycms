using System;
using System.Collections.Generic;

namespace OrdyCMS.Content.Persistence.Generated.Entities;

public partial class LiteralBinary
{
    public Guid LiteralValueId { get; set; }

    public byte[] Value { get; set; } = null!;

    public virtual LiteralValue LiteralValue { get; set; } = null!;
}
