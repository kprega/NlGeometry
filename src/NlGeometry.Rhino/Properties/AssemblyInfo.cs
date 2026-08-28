using System.Reflection;
using System.Runtime.InteropServices;

// AssemblyTitle is intentionally omitted here: unlike the brief's assumption, this project's
// actual (pre-existing, Task 1) csproj does not set GenerateAssemblyInfo=false, so the SDK still
// auto-generates an AssemblyTitleAttribute (defaulting to the AssemblyName) into
// obj/.../NlGeometry.Rhino.AssemblyInfo.cs. Declaring it again here would collide (CS0579
// Duplicate 'AssemblyTitleAttribute'). AssemblyDescription/ComVisible/Guid are not
// SDK-auto-generated (no <Description> MSBuild property is set), so they are safe to keep.
[assembly: AssemblyDescription("Natural-language to Rhino geometry plugin")]
[assembly: ComVisible(false)]
[assembly: Guid("6c1a6c0e-6e0e-4c7a-9b1c-6f6a6e7a9a11")]
