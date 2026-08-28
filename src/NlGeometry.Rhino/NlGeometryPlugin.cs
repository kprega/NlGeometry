using Rhino.PlugIns;
using System.Runtime.InteropServices;

namespace NlGeometry.Rhino;

[Guid("2f6b7c9a-1e3d-4a5b-8c6f-9d1e2f3a4b5c")]
public sealed class NlGeometryPlugin : PlugIn
{
    public NlGeometryPlugin()
    {
        Instance = this;
    }

    public static NlGeometryPlugin Instance { get; private set; } = null!;
}
