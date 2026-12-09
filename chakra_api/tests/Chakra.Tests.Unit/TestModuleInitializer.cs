using System.Runtime.CompilerServices;
using Chakra.BuildingBlocks.Core.Domain;

namespace Chakra.Tests.Unit;

internal static class TestModuleInitializer
{
    [ModuleInitializer]
    internal static void Initialize()
    {
        SnowflakeIdGenerator.Initialize(1);
    }
}
