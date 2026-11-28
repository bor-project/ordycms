using System;
using System.Collections.Generic;

namespace OrdyCMS.Content.Persistence.Generated.Entities;

public partial class ArrayItem
{
    public Guid ArrayValueId { get; set; }

    public int Position { get; set; }

    public Guid ItemValueId { get; set; }

    public virtual DataValue ArrayValue { get; set; } = null!;

    public virtual DataValue ItemValue { get; set; } = null!;
}
