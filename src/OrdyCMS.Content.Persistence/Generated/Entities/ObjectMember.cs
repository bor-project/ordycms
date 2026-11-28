using System;
using System.Collections.Generic;

namespace OrdyCMS.Content.Persistence.Generated.Entities;

public partial class ObjectMember
{
    public Guid ObjectValueId { get; set; }

    public Guid PropertyDefinitionId { get; set; }

    public Guid MemberValueId { get; set; }

    public virtual DataValue MemberValue { get; set; } = null!;

    public virtual DataValue ObjectValue { get; set; } = null!;

    public virtual PropertyDefinition PropertyDefinition { get; set; } = null!;
}
