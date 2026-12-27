using System;
using System.IO;

public static class MonsterPouchAndroidBuildBudgetChecks
{
    public static string Run()
    {
        int passed = 0;
        foreach (long bytes in new long[] { 1, 699999999, 700000000 })
        { MonsterPouchAndroidBuildBudget.Validate(bytes); passed++; }
        foreach (long bytes in new long[] { -1, 0, 700000001, 734003200, 1462118748 })
        {
            bool rejected = false;
            try { MonsterPouchAndroidBuildBudget.Validate(bytes); }
            catch (InvalidDataException) { rejected = true; }
            if (!rejected) throw new Exception("El presupuesto aceptó " + bytes + " bytes");
            passed++;
        }
        return "PASS: " + passed + " size-budget boundary cases; 700 MB decimal limit.";
    }
}
