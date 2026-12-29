using System;
using System.Collections.Generic;

namespace OrdyCMS.Data.Entity;

public partial class ModelDesign
{
    public long Id { get; set; }

    public long ModelVersionId { get; set; }

    public long RootNodeId { get; set; }

    public virtual ModelVersion ModelVersion { get; set; } = null!;

    public virtual DesignNode RootNode { get; set; } = null!;
}
