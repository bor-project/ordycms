using System;
using System.Collections.Generic;

namespace OrdyCMS.Content.Persistence.Generated.Entities;

public partial class ValueKind
{
    public string Code { get; set; } = null!;

    public bool IsScalar { get; set; }

    public virtual ICollection<ConstraintDefinition> ConstraintDefinitions { get; set; } = new List<ConstraintDefinition>();

    public virtual ICollection<LiteralValue> LiteralValues { get; set; } = new List<LiteralValue>();

    public virtual ICollection<TypeDefinition> TypeDefinitions { get; set; } = new List<TypeDefinition>();

    public virtual ICollection<ConstraintDefinition> ConstraintCodes { get; set; } = new List<ConstraintDefinition>();
}
