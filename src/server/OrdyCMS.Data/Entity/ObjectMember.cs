using System;
using System.Collections.Generic;

namespace OrdyCMS.Data.Entity;

public partial class ObjectMember
{
    public long Id { get; set; }

    public long ObjectValueId { get; set; }

    public long PropertyDefinitionId { get; set; }

    public long MemberValueId { get; set; }

    public virtual DataValue MemberValue { get; set; } = null!;

    public virtual DataValue ObjectValue { get; set; } = null!;

    public virtual PropertyDefinition PropertyDefinition { get; set; } = null!;
}
