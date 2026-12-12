using System;
using System.Linq;
using Mono.Cecil;
var a = AssemblyDefinition.ReadAssembly(args[0]);
foreach (var s in args.Skip(1))
{
    if (s.StartsWith("callers:")) { var target = s.Substring(8); foreach (var ty in a.MainModule.GetTypes()) foreach (var m in ty.Methods.Where(m => m.HasBody)) if (m.Body.Instructions.Any(i => i.Operand is MethodReference r && (r.DeclaringType.Name + "::" + r.Name) == target)) Console.WriteLine(m.FullName); continue; }
    if (s.StartsWith("ns:")) { foreach(var n in a.MainModule.GetTypes().Where(t=>t.FullName.Contains(s.Substring(3)))) Console.WriteLine(n.FullName); continue; }
    var q = s.Split(':', 2);
    var t = a.MainModule.GetTypes().FirstOrDefault(t => t.FullName == q[0]) ?? a.MainModule.GetTypes().FirstOrDefault(t => t.Name == q[0]);
    if(t==null) { foreach(var n in a.MainModule.GetTypes().Where(t=>t.Name.Contains(q[0]))) Console.WriteLine(n.FullName); continue; }
    if(q.Length==1) foreach(var f in t.Fields) Console.WriteLine(f.Attributes+" "+f.FullName);
    foreach(var m in t.Methods.Where(m=>q.Length==1 || q[1].Split(',').Any(m.Name.Contains)))
    {
       Console.WriteLine(m.Attributes+" "+m.FullName);
       if(q.Length>1 && m.HasBody) foreach(var i in m.Body.Instructions) Console.WriteLine(i);
    }
}
