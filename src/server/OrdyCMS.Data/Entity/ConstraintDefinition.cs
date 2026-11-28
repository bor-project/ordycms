using System;
using System.Collections.Generic;

namespace OrdyCMS.Data.Entity;

public partial class ConstraintDefinition
{
    public long Id { get; set; }

    public string Code { get; set; } = null!;

    public string ArgumentKindCode { get; set; } = null!;

    public virtual ValueKind ArgumentKindCodeNavigation { get; set; } = null!;

    public virtual ICollection<ConstraintApplicability> ConstraintApplicabilities { get; set; } = new List<ConstraintApplicability>();

    public virtual ICollection<PropertyConstraint> PropertyConstraints { get; set; } = new List<PropertyConstraint>();

    public virtual ICollection<TypeConstraint> TypeConstraints { get; set; } = new List<TypeConstraint>();
}
