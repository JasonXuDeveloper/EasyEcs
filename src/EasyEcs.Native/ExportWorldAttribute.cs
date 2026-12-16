using System;

namespace EasyEcs.Native;

/// <summary>
/// Marks the method that makes the world a native host drives: <c>[ExportWorld] static World Create()</c>, which adds
/// the systems and sets the world up. The generator writes the library's C exports into the same assembly
/// (<c>easyecs_world_create</c> calls this method; <see cref="NativeAbi"/> lists them all), so put it in the project
/// published with Native AOT as the shared library (<c>PublishAot</c>, <c>NativeLib=Shared</c>): only that
/// assembly's exports reach the library. One per compilation (EECS135); static, without parameters, returning a
/// <see cref="World"/>, in a type that is not generic (EECS134). It may be private.
/// </summary>
[AttributeUsage(AttributeTargets.Method, Inherited = false)]
public sealed class ExportWorldAttribute : Attribute;
