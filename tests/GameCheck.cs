using System.Collections.Generic;
using System.IO;
using System.Linq;
using Mono.Cecil;
using Mono.Cecil.Cil;

namespace Tests
{
    /// <summary>Checks that everything the mod uses and patches exists in the installed game.</summary>
    internal static class GameCheck
    {
        internal static void Run(string modDll, string gameDir)
        {
            DefaultAssemblyResolver resolver = new DefaultAssemblyResolver();
            resolver.AddSearchDirectory(Path.Combine(gameDir, "Planet Crafter_Data", "Managed"));
            resolver.AddSearchDirectory(Path.Combine(gameDir, "BepInEx", "core"));
            ModuleDefinition mod = ModuleDefinition.ReadModule(modDll, new ReaderParameters { AssemblyResolver = resolver });

            CheckMembersUsed(mod);
            foreach (TypeDefinition patch in mod.Types)
            {
                CheckPatch(patch);
            }

            foreach (MethodDefinition method in mod.GetTypes().SelectMany(type => type.Methods).Where(method => method.HasBody))
            {
                CheckMembersFoundByName(method);
            }
        }

        private static void CheckMembersUsed(ModuleDefinition mod)
        {
            List<string> missing = mod.GetMemberReferences().Where(used => used.Resolve() == null).Select(used => used.FullName).ToList();
            Program.Check("game members used by the mod exist " + string.Join(", ", missing), missing.Count == 0);
        }

        /// <summary>Harmony needs one method of that name, or of those parameter types, with the arguments that the patch asks for.</summary>
        private static void CheckPatch(TypeDefinition patch)
        {
            CustomAttribute target = patch.CustomAttributes.FirstOrDefault(a => a.AttributeType.Name == "HarmonyPatch" && a.ConstructorArguments.Count > 1);
            if (target == null)
            {
                return;
            }

            TypeDefinition type = ((TypeReference)target.ConstructorArguments[0].Value).Resolve();
            string name = (string)target.ConstructorArguments[1].Value;
            List<MethodDefinition> methods = type.Methods.Where(method => method.Name == name).ToList();
            if (target.ConstructorArguments.Count > 2)
            {
                CustomAttributeArgument[] types = (CustomAttributeArgument[])target.ConstructorArguments[2].Value;
                IEnumerable<string> typeNames = types.Select(argument => ((TypeReference)argument.Value).FullName);
                methods = methods.Where(method => method.Parameters.Select(p => p.ParameterType.FullName).SequenceEqual(typeNames)).ToList();
            }

            IEnumerable<string> asked = patch.Methods.SelectMany(method => method.Parameters).Select(p => p.Name).Where(p => !p.StartsWith("__"));
            bool ok = methods.Count == 1 && asked.All(argument => methods[0].Parameters.Any(p => p.Name == argument));
            Program.Check("patched method exists: " + type.Name + "." + name, ok);
        }

        /// <summary>Finds typeof(Type) followed by "name", as in AccessTools.Method(typeof(Type), "name").</summary>
        private static void CheckMembersFoundByName(MethodDefinition method)
        {
            foreach (Instruction text in method.Body.Instructions.Where(i => i.OpCode == OpCodes.Ldstr))
            {
                Instruction typeOf = text.Previous?.Previous;
                if (typeOf?.OpCode == OpCodes.Ldtoken && typeOf.Operand is TypeReference type)
                {
                    string name = (string)text.Operand;
                    TypeDefinition owner = type.Resolve();
                    Program.Check("member found by name exists: " + owner.Name + "." + name,
                        owner.Methods.Count(m => m.Name == name) == 1 || owner.Fields.Any(f => f.Name == name));
                }
            }
        }
    }
}
