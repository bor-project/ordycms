using System;
using System.Collections.Generic;

namespace OrdyCMS.Content.Persistence.Generated.Entities;

public partial class TypeConstraint
{
    public Guid TypeDefinitionId { get; set; }

    public string ConstraintCode { get; set; } = null!;

    public Guid ArgumentValueId { get; set; }

    public virtual LiteralValue ArgumentValue { get; set; } = null!;

    public virtual ConstraintDefinition ConstraintCodeNavigation { get; set; } = null!;

    public virtual TypeDefinition TypeDefinition { get; set; } = null!;
}
