using System;
using System.Collections.Generic;

namespace OrdyCMS.Data.Entity;

public partial class TypeDefinition
{
    public long Id { get; set; }

    public long ModelVersionId { get; set; }

    public string Code { get; set; } = null!;

    public string ValueKindCode { get; set; } = null!;

    public virtual ICollection<ArrayDefinition> ArrayDefinitionItemTypes { get; set; } = new List<ArrayDefinition>();

    public virtual ArrayDefinition? ArrayDefinitionTypeDefinition { get; set; }

    public virtual ICollection<ContentRevision> ContentRevisions { get; set; } = new List<ContentRevision>();

    public virtual ICollection<DataValue> DataValues { get; set; } = new List<DataValue>();

    public virtual ICollection<ModelType> ModelTypes { get; set; } = new List<ModelType>();

    public virtual ModelVersion ModelVersion { get; set; } = null!;

    public virtual ICollection<PropertyDefinition> PropertyDefinitionOwnerTypes { get; set; } = new List<PropertyDefinition>();

    public virtual ICollection<PropertyDefinition> PropertyDefinitionValueTypes { get; set; } = new List<PropertyDefinition>();

    public virtual ICollection<TypeConstraint> TypeConstraints { get; set; } = new List<TypeConstraint>();

    public virtual TypeEnumeration? TypeEnumeration { get; set; }

    public virtual ValueKind ValueKindCodeNavigation { get; set; } = null!;
}
