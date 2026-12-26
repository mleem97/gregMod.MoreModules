using System;
using GregModMoreModules;

ModuleRegistry.Register(1000, new ModuleRegistry.Entry(20f, 3, 1000, 3));
ModuleRegistry.Register(1001, new ModuleRegistry.Entry(40f, 3, 1001, 3));
ModuleRegistry.Register(1008, new ModuleRegistry.Entry(2f, 1, 1008, 1));
ModuleRegistry.Register(1007, new ModuleRegistry.Entry(2f, 0, 1007, 0));

int assertions = 0;
void Check(string name, int expected, int actual) {
    if (expected != actual) throw new Exception($"{name}: expected {expected}, got {actual}");
    assertions++;
    Console.WriteLine("PASS " + name);
}
int Match(int id, int form, float speed, float vanilla) =>
    ModuleIdentity.FindUniqueVariant(id, form, speed, vanilla, ModuleRegistry.Entries,
        (a,b) => Math.Abs(a-b)<0.00001f);
Check("loose QSFP28 from vanilla ID", 1000, Match(3,3,20,8));
Check("different custom tier", 1001, Match(3,3,40,8));
Check("vanilla QSFP+ remains vanilla", -1, Match(3,3,8,8));
Check("vanilla SFP+ identical speed remains vanilla", -1, Match(1,1,2,2));
Check("vanilla RJ45 identical speed remains vanilla", -1, Match(0,0,2,2));
Check("wrong form is not relabeled", -1, Match(3,1,20,8));
Check("unknown speed is not relabeled", -1, Match(3,3,123,8));
ModuleRegistry.Register(1099, new ModuleRegistry.Entry(20f, 3, 1099, 3));
Check("ambiguous variants are not guessed", -1, Match(3,3,20,8));
Console.WriteLine($"{assertions} assertions passed.");
