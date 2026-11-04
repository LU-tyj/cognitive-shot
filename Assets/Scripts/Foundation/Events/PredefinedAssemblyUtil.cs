using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;

namespace Utils.EventBus
{
    public static class PredefinedAssemblyUtil
    {
        /// <summary>Explicit assemblies prevent assumptions about Unity's default assembly names.</summary>
        public static List<Type> GetTypes(Type interfaceType, params Assembly[] assemblies) =>
            assemblies.SelectMany(a => a.GetTypes()).Where(t => t != interfaceType &&
                !t.IsAbstract && interfaceType.IsAssignableFrom(t)).ToList();
    }
}
