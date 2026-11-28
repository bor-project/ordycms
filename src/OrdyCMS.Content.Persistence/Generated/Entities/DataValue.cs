using System;
using System.Collections.Generic;

namespace OrdyCMS.Content.Persistence.Generated.Entities;

public partial class DataValue
{
    public Guid Id { get; set; }

    public Guid ContentItemId { get; set; }

    public Guid TypeDefinitionId { get; set; }

    public Guid? LiteralValueId { get; set; }

    public virtual ICollection<ArrayItem> ArrayItemArrayValues { get; set; } = new List<ArrayItem>();

    public virtual ICollection<ArrayItem> ArrayItemItemValues { get; set; } = new List<ArrayItem>();

    public virtual ContentItem ContentItem { get; set; } = null!;

    public virtual ContentRoot? ContentRoot { get; set; }

    public virtual LiteralValue? LiteralValue { get; set; }

    public virtual ICollection<ObjectMember> ObjectMemberMemberValues { get; set; } = new List<ObjectMember>();

    public virtual ICollection<ObjectMember> ObjectMemberObjectValues { get; set; } = new List<ObjectMember>();

    public virtual TypeDefinition TypeDefinition { get; set; } = null!;
}
