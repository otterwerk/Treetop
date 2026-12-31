using System.Runtime.InteropServices;
using System.Text;

namespace OtterKit.App;

/// <summary>Which app keeps a token for which organization. The token itself is read only when it is used.</summary>
public sealed record SavedToken(string App, string Organization);

/// <summary>
/// The Azure DevOps tokens of the Otterwerk apps, in the Credential Manager of Windows or the keyring of Linux (the
/// Secret Service). Every app has an entry of its own, so removing one never takes another app's connection away, and
/// every app can see the others' to offer them. Never in a file.
/// </summary>
/// <remarks>
/// On Linux this talks to the Secret Service itself, not to libsecret's "password" functions: inside a Flatpak those
/// keep a file per app, which no other app can see. A Flatpak needs --talk-name=org.freedesktop.secrets.
/// </remarks>
public static partial class AzureTokens
{
    private const string Prefix = "Otterwerk:azure:";

    private static string Target(string app, string organization) => Prefix + app + ":" + organization.ToLowerInvariant();

    /// <summary>Whether there is a store to share through. Without one an app keeps its token its own way.</summary>
    public static bool Works() => OperatingSystem.IsWindows() || Linux.Search() is not null;

    /// <summary>Every saved token of every app, by app and organization.</summary>
    public static IReadOnlyList<SavedToken> All() => [.. (OperatingSystem.IsWindows() ? Windows.Search() : Linux.Search() ?? [])
        .OrderBy(t => t.App, StringComparer.Ordinal).ThenBy(t => t.Organization, StringComparer.Ordinal)];

    public static string? Read(string app, string organization) =>
        OperatingSystem.IsWindows() ? Windows.Read(Target(app, organization)) : Linux.Read(app, organization.ToLowerInvariant());

    /// <summary>False when it couldn't be saved.</summary>
    public static bool Write(string app, string organization, string token) =>
        OperatingSystem.IsWindows() ? Windows.Write(Target(app, organization), token) : Linux.Write(app, organization.ToLowerInvariant(), token);

    public static void Delete(string app, string organization)
    {
        if (OperatingSystem.IsWindows())
            Windows.Delete(Target(app, organization));
        else
            Linux.Delete(app, organization.ToLowerInvariant());
    }

    private static partial class Windows
    {
        [StructLayout(LayoutKind.Sequential)]
        private struct Credential
        {
            public uint Flags, Type;
            public nint TargetName, Comment;
            public long LastWritten;
            public uint BlobSize;
            public nint Blob;
            public uint Persist, AttributeCount;
            public nint Attributes, TargetAlias, UserName;
        }

        [LibraryImport("advapi32", EntryPoint = "CredReadW", StringMarshalling = StringMarshalling.Utf16)]
        [return: MarshalAs(UnmanagedType.Bool)] private static partial bool CredRead(string target, uint type, uint flags, out nint credential);
        [LibraryImport("advapi32", EntryPoint = "CredWriteW")]
        [return: MarshalAs(UnmanagedType.Bool)] private static partial bool CredWrite(in Credential credential, uint flags);
        [LibraryImport("advapi32", EntryPoint = "CredDeleteW", StringMarshalling = StringMarshalling.Utf16)]
        [return: MarshalAs(UnmanagedType.Bool)] private static partial bool CredDelete(string target, uint type, uint flags);
        [LibraryImport("advapi32", EntryPoint = "CredEnumerateW", StringMarshalling = StringMarshalling.Utf16)]
        [return: MarshalAs(UnmanagedType.Bool)] private static partial bool CredEnumerate(string filter, uint flags, out uint count, out nint credentials);
        [LibraryImport("advapi32")] private static partial void CredFree(nint buffer);

        public static IEnumerable<SavedToken> Search()
        {
            if (!CredEnumerate(Prefix + "*", 0, out var count, out var list))
                return [];
            try
            {
                var found = new List<SavedToken>();
                for (var i = 0; i < count; i++)
                {
                    var one = Marshal.PtrToStructure<Credential>(Marshal.ReadIntPtr(list, i * IntPtr.Size));
                    var name = Marshal.PtrToStringUni(one.TargetName)![Prefix.Length..].Split(':', 2);
                    if (one.Type == 1 && name.Length == 2)
                        found.Add(new(name[0], name[1]));
                }
                return found;
            }
            finally
            {
                CredFree(list);
            }
        }

        public static string? Read(string target)
        {
            if (!CredRead(target, 1, 0, out var pointer))
                return null;
            try
            {
                var found = Marshal.PtrToStructure<Credential>(pointer);
                var bytes = new byte[found.BlobSize];
                Marshal.Copy(found.Blob, bytes, 0, bytes.Length);
                return Encoding.Unicode.GetString(bytes);
            }
            finally
            {
                CredFree(pointer);
            }
        }

        public static bool Write(string target, string token)
        {
            var bytes = Encoding.Unicode.GetBytes(token);
            var name = Marshal.StringToCoTaskMemUni(target);
            var blob = Marshal.AllocCoTaskMem(bytes.Length);
            try
            {
                Marshal.Copy(bytes, 0, blob, bytes.Length);
                // Generic, kept on this computer
                return CredWrite(new() { Type = 1, TargetName = name, UserName = name, Blob = blob, BlobSize = (uint)bytes.Length, Persist = 2 }, 0);
            }
            finally
            {
                Marshal.FreeCoTaskMem(name);
                Marshal.FreeCoTaskMem(blob);
            }
        }

        public static void Delete(string target) => CredDelete(target, 1, 0);
    }

    private static partial class Linux
    {
        private const string Secret = "libsecret-1.so.0", Glib = "libglib-2.0.so.0", GObject = "libgobject-2.0.so.0";
        private const int All = 1 << 1; // SECRET_SEARCH_ALL

        [StructLayout(LayoutKind.Sequential)]
        private struct Attribute
        {
            public nint Name;
            public int Type; // 0: text
        }

        // SecretSchema of libsecret: a name, flags, up to 32 attributes and some room it keeps for itself.
        [StructLayout(LayoutKind.Sequential)]
        private struct Schema
        {
            public nint Name;
            public int Flags;
            [MarshalAs(UnmanagedType.ByValArray, SizeConst = 32)] public Attribute[] Attributes;
            public int Reserved;
            public nint R1, R2, R3, R4, R5, R6, R7;
        }

        private static readonly nint AppKey = Marshal.StringToCoTaskMemUTF8("app");
        private static readonly nint OrganizationKey = Marshal.StringToCoTaskMemUTF8("organization");
        private static readonly nint Shared = Make();

        private static nint Make()
        {
            var schema = new Schema { Name = Marshal.StringToCoTaskMemUTF8("io.github.otterwerk.AzureDevOps"), Attributes = new Attribute[32] };
            schema.Attributes[0] = new() { Name = AppKey };
            schema.Attributes[1] = new() { Name = OrganizationKey };
            var at = Marshal.AllocCoTaskMem(Marshal.SizeOf<Schema>());
            Marshal.StructureToPtr(schema, at, false);
            return at;
        }

        [LibraryImport(Glib, StringMarshalling = StringMarshalling.Utf8)] private static partial nint g_hash_table_new(nint hash, nint equal);
        [LibraryImport(Glib)] private static partial void g_hash_table_insert(nint table, nint key, nint value);
        [LibraryImport(Glib)] private static partial nint g_hash_table_lookup(nint table, nint key);
        [LibraryImport(Glib)] private static partial void g_hash_table_unref(nint table);
        [LibraryImport(Glib)] private static partial void g_list_free(nint list);
        [LibraryImport(Glib)] private static partial void g_error_free(nint error);
        [LibraryImport(GObject)] private static partial void g_object_unref(nint instance);
        [LibraryImport(Secret, StringMarshalling = StringMarshalling.Utf8)] private static partial int secret_service_store_sync(nint service, nint schema, nint attributes, nint collection, string label, nint value, nint cancellable, out nint error);
        [LibraryImport(Secret)] private static partial nint secret_service_lookup_sync(nint service, nint schema, nint attributes, nint cancellable, out nint error);
        [LibraryImport(Secret)] private static partial int secret_service_clear_sync(nint service, nint schema, nint attributes, nint cancellable, out nint error);
        [LibraryImport(Secret)] private static partial nint secret_service_search_sync(nint service, nint schema, nint attributes, int flags, nint cancellable, out nint error);
        [LibraryImport(Secret)] private static partial nint secret_item_get_attributes(nint item);
        [LibraryImport(Secret, StringMarshalling = StringMarshalling.Utf8)] private static partial nint secret_value_new(string secret, nint length, string contentType);
        [LibraryImport(Secret)] private static partial nint secret_value_get_text(nint value);
        [LibraryImport(Secret)] private static partial void secret_value_unref(nint value);

        // Runs one call with the attributes it wants. Default when there is no Secret Service to talk to.
        private static T? With<T>(string? app, string? organization, Func<nint, (T Result, nint Error)> call)
        {
            var values = new List<nint>();
            try
            {
                var glib = NativeLibrary.Load(Glib);
                var table = g_hash_table_new(NativeLibrary.GetExport(glib, "g_str_hash"), NativeLibrary.GetExport(glib, "g_str_equal"));
                try
                {
                    foreach (var (key, text) in new[] { (AppKey, app), (OrganizationKey, organization) })
                        if (text is not null)
                        {
                            values.Add(Marshal.StringToCoTaskMemUTF8(text));
                            g_hash_table_insert(table, key, values[^1]);
                        }
                    var (result, error) = call(table);
                    if (error == 0)
                        return result;
                    g_error_free(error);
                    return default;
                }
                finally
                {
                    g_hash_table_unref(table);
                    values.ForEach(Marshal.FreeCoTaskMem);
                }
            }
            catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException)
            {
                return default;
            }
        }

        public static List<SavedToken>? Search() => With(null, null, table =>
        {
            var list = secret_service_search_sync(0, Shared, table, All, 0, out var error);
            if (error != 0)
                return ((List<SavedToken>?)null, error);
            var found = new List<SavedToken>();
            // A GList: the item, then the next one.
            for (var node = list; node != 0; node = Marshal.ReadIntPtr(node, IntPtr.Size))
            {
                var item = Marshal.ReadIntPtr(node);
                var attributes = secret_item_get_attributes(item);
                var app = Marshal.StringToCoTaskMemUTF8("app");
                var organization = Marshal.StringToCoTaskMemUTF8("organization");
                if (Marshal.PtrToStringUTF8(g_hash_table_lookup(attributes, app)) is { } a
                    && Marshal.PtrToStringUTF8(g_hash_table_lookup(attributes, organization)) is { } o)
                    found.Add(new(a, o));
                Marshal.FreeCoTaskMem(app);
                Marshal.FreeCoTaskMem(organization);
                g_hash_table_unref(attributes);
                g_object_unref(item);
            }
            g_list_free(list);
            return (found, 0);
        });

        public static string? Read(string app, string organization) => With(app, organization, table =>
        {
            var value = secret_service_lookup_sync(0, Shared, table, 0, out var error);
            if (value == 0)
                return ((string?)null, error);
            var token = Marshal.PtrToStringUTF8(secret_value_get_text(value));
            secret_value_unref(value);
            return (token, error);
        });

        public static bool Write(string app, string organization, string token) => With(app, organization, table =>
        {
            var value = secret_value_new(token, -1, "text/plain");
            var done = secret_service_store_sync(0, Shared, table, 0, $"{app} (Azure DevOps, {organization})", value, 0, out var error);
            secret_value_unref(value);
            return (done != 0, error);
        });

        public static void Delete(string app, string organization) => With(app, organization, table =>
        {
            secret_service_clear_sync(0, Shared, table, 0, out var error);
            return (true, error);
        });
    }
}
