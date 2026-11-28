using System;
using System.Collections.Generic;

namespace OrdyCMS.Content.Persistence.Generated.Entities;

public partial class PropertyDefinition
{
    public Guid Id { get; set; }

    public Guid OwnerTypeId { get; set; }

    public string Code { get; set; } = null!;

    public Guid ValueTypeId { get; set; }

    public bool IsRequired { get; set; }

    public virtual ICollection<ObjectMember> ObjectMembers { get; set; } = new List<ObjectMember>();

    public virtual TypeDefinition OwnerType { get; set; } = null!;

    public virtual ICollection<PropertyConstraint> PropertyConstraints { get; set; } = new List<PropertyConstraint>();

    public virtual TypeDefinition ValueType { get; set; } = null!;
}
