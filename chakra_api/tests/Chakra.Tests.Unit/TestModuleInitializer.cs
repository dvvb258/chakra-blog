using System.Runtime.CompilerServices;
using SharedKernel.Domain;

namespace ChakraCore.Tests.Unit;

internal static class TestModuleInitializer
{
    [ModuleInitializer]
    internal static void Initialize()
    {
        SnowflakeIdGenerator.Initialize(1);
    }
}
