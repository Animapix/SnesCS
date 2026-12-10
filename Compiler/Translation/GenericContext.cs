// SPDX-License-Identifier: MPL-2.0
#nullable enable annotations
using System.Reflection;

// A method of a generic class, such as FixedList<Position>.Add, has the IL of FixedList<T>.Add. Its tokens
// name T and FixedList<T>: resolving them with the type arguments of the class gives the concrete types,
// fields and methods. Each closed class is compiled on its own, like a separate class.
static class GenericContext
{
    static Type[]? TypeArguments(MethodBase m) => m.DeclaringType is { IsGenericType: true } type ? type.GetGenericArguments() : null;
    static Type[]? MethodArguments(MethodBase m) => m.IsGenericMethod ? m.GetGenericArguments() : null;

    public static FieldInfo? ResolveField(this MethodBase m, int token) => m.Module.ResolveField(token, TypeArguments(m), MethodArguments(m));
    public static MethodBase? ResolveMethod(this MethodBase m, int token) => m.Module.ResolveMethod(token, TypeArguments(m), MethodArguments(m));
    public static Type ResolveType(this MethodBase m, int token) => m.Module.ResolveType(token, TypeArguments(m), MethodArguments(m));
}
