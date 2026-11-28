using System;
using System.Collections.Generic;

namespace OrdyCMS.Content.Persistence.Generated.Entities;

public partial class LiteralUuid
{
    public Guid LiteralValueId { get; set; }

    public Guid Value { get; set; }

    public virtual LiteralValue LiteralValue { get; set; } = null!;
}
