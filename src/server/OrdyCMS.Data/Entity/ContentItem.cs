using System;
using System.Collections.Generic;

namespace OrdyCMS.Data.Entity;

public partial class ContentItem
{
    public long Id { get; set; }

    public Guid PublicId { get; set; }

    public virtual ICollection<ContentActivation> ContentActivations { get; set; } = new List<ContentActivation>();

    public virtual ContentRemoval? ContentRemoval { get; set; }

    public virtual ICollection<ContentRevision> ContentRevisions { get; set; } = new List<ContentRevision>();

    public virtual ICollection<InstanceReference> InstanceReferences { get; set; } = new List<InstanceReference>();
}
