// SPDX-License-Identifier: MPL-2.0
namespace SuperNes;

/// <summary>A read-only ROM catalog with one selected language per instance.</summary>
public sealed class MessageCatalog
{
    readonly int languages;
    int messages;

    /// <param name="file">Project-relative path to a .messages.json catalog.</param>
    /// <param name="language">Initial case-sensitive language identifier.</param>
    public MessageCatalog(string file, string language)
    {
        int descriptor = Text.GetDescriptor(file);
        if (Bus.Read8(descriptor + 24) == 0x4d)
        {
            languages = Graphics.ReadInt32(descriptor);
            SetLanguage(language);
        }
    }

    /// <summary>Selects a language. Returns false and retains the current language if unknown.</summary>
    /// <param name="language">Case-sensitive language identifier.</param>
    public bool SetLanguage(string language)
    {
        int table = Lookup(languages, Text.GetDescriptor(language));
        if (table == 0) return false;
        messages = table;
        return true;
    }

    /// <summary>Returns the translated ROM string, or an empty string if no translation is selected or found.</summary>
    /// <param name="identifier">Case-sensitive message identifier.</param>
    public string Get(string identifier)
    {
        int address = Lookup(messages, Text.GetDescriptor(identifier));
        return address == 0 ? "" : Text.FromDescriptor(address);
    }

    static int Lookup(int table, int key)
    {
        if (table == 0) return 0;
        int low = 0, high = Graphics.ReadInt32(table) - 1;
        while (low <= high)
        {
            int mid = (low + high) >> 1;
            int record = table + 4 + (mid << 3);
            int found = Graphics.ReadInt32(record);
            if (found == key) return Graphics.ReadInt32(record + 4);
            if (found < key) low = mid + 1;
            else high = mid - 1;
        }
        return 0;
    }
}
