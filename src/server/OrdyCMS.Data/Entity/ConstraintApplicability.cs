using System;
using System.Collections.Generic;

namespace OrdyCMS.Data.Entity;

public partial class ConstraintApplicability
{
    public long Id { get; set; }

    public string ConstraintCode { get; set; } = null!;

    public string ValueKindCode { get; set; } = null!;

    public virtual ConstraintDefinition ConstraintCodeNavigation { get; set; } = null!;

    public virtual ValueKind ValueKindCodeNavigation { get; set; } = null!;
}
