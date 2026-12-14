using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace BadWolfAlarm;

// Enumerate the current user's Start menu application identities through the
// Shell AppsFolder, the same source documented by Microsoft for finding AUMIDs.
internal static class InstalledNotificationApps
{
    public static IReadOnlyList<NotificationAppPicker.Choice> Read()
    {
        var result = new List<NotificationAppPicker.Choice>();
        object? shell = null, folder = null, items = null;
        try
        {
            var type = Type.GetTypeFromProgID("Shell.Application");
            if (type == null) return result;
            shell = Activator.CreateInstance(type);
            if (shell == null) return result;
            folder = ((dynamic)shell).NameSpace("shell:::{4234d49b-0245-4df3-b780-3893943456e1}");
            if (folder == null) return result;
            items = ((dynamic)folder).Items();
            if (items == null) return result;
            int count = ((dynamic)items).Count;
            for (int i = 0; i < count; i++)
            {
                object? item = null;
                try
                {
                    item = ((dynamic)items).Item(i);
                    if (item == null) continue;
                    string? id = ((dynamic)item).Path as string;
                    string? name = ((dynamic)item).Name as string;
                    if (!string.IsNullOrWhiteSpace(id))
                        result.Add(new(id, string.IsNullOrWhiteSpace(name) ? id : name));
                }
                catch { /* Skip inaccessible entries, retain the others. */ }
                finally { Release(item); }
            }
        }
        catch { /* Actual notification sources remain available if Shell fails. */ }
        finally { Release(items); Release(folder); Release(shell); }
        return result;
    }

    private static void Release(object? obj)
    {
        try { if (obj != null && Marshal.IsComObject(obj)) Marshal.ReleaseComObject(obj); }
        catch { }
    }
}
