using System;
using System.Diagnostics;
using System.Reflection;
using Xunit;

namespace Chuvadi.Text.Shaping.Tests;

/// <summary>
/// A test that counts allocations. It runs only when the shaper is built optimised (Release): a Debug build keeps
/// temporaries the optimiser removes, so the count is not the shipped code's (D-514 stage 7 audit, TS-07).
/// </summary>
[AttributeUsage(AttributeTargets.Method)]
public sealed class AllocationFactAttribute : FactAttribute
{
    public AllocationFactAttribute()
    {
        DebuggableAttribute? debuggable = typeof(TextShaper).Assembly.GetCustomAttribute<DebuggableAttribute>();
        if (debuggable is { IsJITOptimizerDisabled: true })
        {
            Skip = "Counts allocations, so it runs only against an optimised (Release) build: dotnet test -c Release.";
        }
    }
}
