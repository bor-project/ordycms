using System;
using System.Collections.Generic;

namespace OrdyCMS.Content.Persistence.Generated.Entities;

public partial class LiteralValue
{
    public Guid Id { get; set; }

    public string ValueKindCode { get; set; } = null!;

    public virtual ICollection<DataValue> DataValues { get; set; } = new List<DataValue>();

    public virtual ICollection<EnumerationItem> EnumerationItems { get; set; } = new List<EnumerationItem>();

    public virtual LiteralBinary? LiteralBinary { get; set; }

    public virtual LiteralBoolean? LiteralBoolean { get; set; }

    public virtual LiteralDecimal? LiteralDecimal { get; set; }

    public virtual LiteralInteger? LiteralInteger { get; set; }

    public virtual LiteralText? LiteralText { get; set; }

    public virtual LiteralTimestamp? LiteralTimestamp { get; set; }

    public virtual LiteralUuid? LiteralUuid { get; set; }

    public virtual ICollection<PropertyConstraint> PropertyConstraints { get; set; } = new List<PropertyConstraint>();

    public virtual ICollection<TypeConstraint> TypeConstraints { get; set; } = new List<TypeConstraint>();

    public virtual ValueKind ValueKindCodeNavigation { get; set; } = null!;
}
