using System;
using System.Collections.Generic;

namespace OrdyCMS.Content.Persistence.Generated.Entities;

public partial class TypeDefinition
{
    public Guid Id { get; set; }

    public Guid ModelVersionId { get; set; }

    public string Code { get; set; } = null!;

    public string ValueKindCode { get; set; } = null!;

    public virtual ICollection<ArrayDefinition> ArrayDefinitionItemTypes { get; set; } = new List<ArrayDefinition>();

    public virtual ArrayDefinition? ArrayDefinitionTypeDefinition { get; set; }

    public virtual ICollection<ContentItem> ContentItems { get; set; } = new List<ContentItem>();

    public virtual ICollection<DataValue> DataValues { get; set; } = new List<DataValue>();

    public virtual ModelVersion ModelVersion { get; set; } = null!;

    public virtual ICollection<PropertyDefinition> PropertyDefinitionOwnerTypes { get; set; } = new List<PropertyDefinition>();

    public virtual ICollection<PropertyDefinition> PropertyDefinitionValueTypes { get; set; } = new List<PropertyDefinition>();

    public virtual ICollection<TypeConstraint> TypeConstraints { get; set; } = new List<TypeConstraint>();

    public virtual TypeEnumeration? TypeEnumeration { get; set; }

    public virtual ValueKind ValueKindCodeNavigation { get; set; } = null!;
}
