// Copyright (c) Microsoft. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System;

namespace Microsoft.Build.Framework;

/// <summary>
/// Marks a task as safe to run in-process in MSBuild's multithreaded mode (<c>-mt</c>).
/// </summary>
/// <remarks>
/// MSBuild detects this attribute by its full name only, so this polyfill opts in without requiring a newer
/// Microsoft.Build.Framework reference. Older MSBuild versions ignore it.
/// </remarks>
[AttributeUsage(AttributeTargets.Class, AllowMultiple = false, Inherited = false)]
internal sealed class MSBuildMultiThreadableTaskAttribute : Attribute
{
}
