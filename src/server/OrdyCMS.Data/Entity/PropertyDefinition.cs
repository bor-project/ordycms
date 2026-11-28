using System;
using System.Collections.Generic;

namespace OrdyCMS.Data.Entity;

public partial class PropertyDefinition
{
    public long Id { get; set; }

    public long OwnerTypeId { get; set; }

    public string Code { get; set; } = null!;

    public long ValueTypeId { get; set; }

    public bool IsRequired { get; set; }

    public virtual ICollection<ObjectMember> ObjectMembers { get; set; } = new List<ObjectMember>();

    public virtual TypeDefinition OwnerType { get; set; } = null!;

    public virtual ICollection<PropertyConstraint> PropertyConstraints { get; set; } = new List<PropertyConstraint>();

    public virtual TypeDefinition ValueType { get; set; } = null!;
}
