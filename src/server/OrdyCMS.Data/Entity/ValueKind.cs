using System;
using System.Collections.Generic;

namespace OrdyCMS.Data.Entity;

public partial class ValueKind
{
    public long Id { get; set; }

    public string Code { get; set; } = null!;

    public bool IsScalar { get; set; }

    public virtual ICollection<ConstraintApplicability> ConstraintApplicabilities { get; set; } = new List<ConstraintApplicability>();

    public virtual ICollection<ConstraintDefinition> ConstraintDefinitions { get; set; } = new List<ConstraintDefinition>();

    public virtual ICollection<LiteralValue> LiteralValues { get; set; } = new List<LiteralValue>();

    public virtual ICollection<TypeDefinition> TypeDefinitions { get; set; } = new List<TypeDefinition>();
}
