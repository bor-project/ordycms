using System;
using System.Collections.Generic;

namespace OrdyCMS.Data.Entity;

public partial class DataValue
{
    public long Id { get; set; }

    public long ContentRevisionId { get; set; }

    public long TypeDefinitionId { get; set; }

    public long? LiteralValueId { get; set; }

    public virtual ICollection<ArrayItem> ArrayItemArrayValues { get; set; } = new List<ArrayItem>();

    public virtual ICollection<ArrayItem> ArrayItemItemValues { get; set; } = new List<ArrayItem>();

    public virtual ContentRevision ContentRevision { get; set; } = null!;

    public virtual ICollection<ContentRoot> ContentRoots { get; set; } = new List<ContentRoot>();

    public virtual ICollection<DesignNode> DesignNodes { get; set; } = new List<DesignNode>();

    public virtual InstanceReference? InstanceReference { get; set; }

    public virtual LiteralValue? LiteralValue { get; set; }

    public virtual ICollection<ObjectMember> ObjectMemberMemberValues { get; set; } = new List<ObjectMember>();

    public virtual ICollection<ObjectMember> ObjectMemberObjectValues { get; set; } = new List<ObjectMember>();

    public virtual TypeDefinition TypeDefinition { get; set; } = null!;
}
