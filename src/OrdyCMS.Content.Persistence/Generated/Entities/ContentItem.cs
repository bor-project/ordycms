using System;
using System.Collections.Generic;

namespace OrdyCMS.Content.Persistence.Generated.Entities;

public partial class ContentItem
{
    public Guid Id { get; set; }

    public Guid TypeDefinitionId { get; set; }

    public long Revision { get; set; }

    public virtual ContentRoot? ContentRoot { get; set; }

    public virtual ICollection<DataValue> DataValues { get; set; } = new List<DataValue>();

    public virtual TypeDefinition TypeDefinition { get; set; } = null!;
}
