using Xunit;

namespace AccessMind.SharpLouis.Tests;

/// <summary>
/// The test classes that call into the native engines. xUnit runs the classes of one collection serially,
/// so a test that clears the process-global table caches never races another class's translations.
/// </summary>
[CollectionDefinition(Name)]
public sealed class NativeCollection {
    public const string Name = "Native";
}
