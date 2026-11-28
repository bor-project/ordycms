using System;
using System.Collections.Generic;

namespace OrdyCMS.Data.Entity;

public partial class ArrayItem
{
    public long Id { get; set; }

    public long ArrayValueId { get; set; }

    public int Position { get; set; }

    public long ItemValueId { get; set; }

    public virtual DataValue ArrayValue { get; set; } = null!;

    public virtual DataValue ItemValue { get; set; } = null!;
}
