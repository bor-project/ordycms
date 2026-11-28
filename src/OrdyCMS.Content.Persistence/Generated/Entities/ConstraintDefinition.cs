using System;
using System.Collections.Generic;

namespace OrdyCMS.Content.Persistence.Generated.Entities;

public partial class ConstraintDefinition
{
    public string Code { get; set; } = null!;

    public string ArgumentKindCode { get; set; } = null!;

    public virtual ValueKind ArgumentKindCodeNavigation { get; set; } = null!;

    public virtual ICollection<PropertyConstraint> PropertyConstraints { get; set; } = new List<PropertyConstraint>();

    public virtual ICollection<TypeConstraint> TypeConstraints { get; set; } = new List<TypeConstraint>();

    public virtual ICollection<ValueKind> ValueKindCodes { get; set; } = new List<ValueKind>();
}
