using System;
using System.Collections.Generic;

namespace OrdyCMS.Data.Entity;

public partial class PropertyConstraint
{
    public long Id { get; set; }

    public long PropertyDefinitionId { get; set; }

    public string ConstraintCode { get; set; } = null!;

    public long ArgumentValueId { get; set; }

    public virtual LiteralValue ArgumentValue { get; set; } = null!;

    public virtual ConstraintDefinition ConstraintCodeNavigation { get; set; } = null!;

    public virtual PropertyDefinition PropertyDefinition { get; set; } = null!;
}
