using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Security.AccessControl;
using System.Security.Principal;

namespace Synapbiz.Brain.Authoring;

/// <summary>One allow or deny entry of a Windows folder's access list, reduced to what the trust rule reads.</summary>
/// <param name="Sid">The security identifier of the principal, in its text form.</param>
/// <param name="Allow">True for an allow entry, false for a deny entry.</param>
/// <param name="InheritOnly">True when the entry applies only to what is inside the folder, not to the folder itself.</param>
/// <param name="Rights">The rights the entry names, as the bits of <see cref="FileSystemRights"/>.</param>
internal readonly record struct AclEntry(string Sid, bool Allow, bool InheritOnly, int Rights);

/// <summary>
/// Whether a folder can be changed only by the account the service runs as (or by the administrators of the machine). The workspace checks
/// that its own folder and every folder above it pass, so a lower-trust process cannot rename or replace a folder between the moment
/// <see cref="FileAuthoringStore"/> checks it for links and the moment it reads or writes through it (scan #16). A reason is a fixed English
/// sentence fragment: it never holds a path or an account name.
/// </summary>
/// <remarks>
/// <para>Linux: the owner and mode are read with <c>statx</c> on the folder itself (no link followed). The workspace and the folders inside it
/// must be owned by the effective user and be writable by neither the group nor others; a folder above must be owned by the effective user or by
/// root and, when the group or others can write it, must carry the sticky bit and have, below it on the path, a folder owned by the effective
/// user or by root.</para>
/// <para>Other Unix systems (macOS, BSD): only the mode is read (<see cref="File.GetUnixFileMode(string)"/>), with the same rules. Residual
/// risk: the owner is NOT checked on these platforms, so a folder owned by another account that has no group or other write permission is
/// accepted, and so is a sticky folder whatever owns the folder below it.</para>
/// <para>Windows: the owner must be this account, the Administrators group, SYSTEM or TrustedInstaller; no other principal may be allowed to
/// delete the folder, change its permissions, take its ownership or delete what is in it, and, for the workspace and the folders inside it, to
/// create files or folders in it or write its attributes. A folder above may let others create files and folders (the root of a drive
/// does). Deny entries are not evaluated.</para>
/// <para>Residual on every platform: POSIX access control lists and Windows group membership of the account itself are not examined, and the
/// check is a snapshot: it cannot see a permission granted after it ran.</para>
/// </remarks>
internal static partial class WorkspaceTrust
{
    private const string CannotInspect = "the folder cannot be inspected";
    private const string WrongOwner = "the folder is owned by another account";
    private const string Writable = "the folder can be written by its group or by everyone";
    private const string StickyChildForeign = "a folder below it that everyone can write belongs to another account";
    private const string AclChange = "another account is allowed to remove the folder, change its permissions or take its ownership";
    private const string AclAdd = "another account is allowed to add files or folders to the folder";

    private const uint GroupWrite = 0x10; // 0o020
    private const uint OtherWrite = 0x2; // 0o002
    private const uint Sticky = 0x200; // 0o1000
    private const uint StatxUid = 0x8;
    private const uint StatxMode = 0x2;

    private static readonly string[] TrustedSids =
    [
        "S-1-5-32-544", // BUILTIN\Administrators
        "S-1-5-18", // SYSTEM
        "S-1-5-80-956008885-3418522649-1831038044-1853292631-2271478464", // NT SERVICE\TrustedInstaller
    ];

    // Bits of FileSystemRights (spelled as numbers: the enum members are marked Windows-only, though the values are plain data).
    // Delete 0x10000, ChangePermissions 0x40000, TakeOwnership 0x80000, DeleteSubdirectoriesAndFiles 0x40.
    private const int RemoveOrReprotect = 0x10000 | 0x40000 | 0x80000 | 0x40;

    // WriteData (create files) 0x2, AppendData (create folders) 0x4, WriteExtendedAttributes 0x10, WriteAttributes 0x100.
    private const int AddOrWrite = 0x2 | 0x4 | 0x10 | 0x100;

    /// <summary>Null when the folder is trusted, else the reason it is not. The folder above the workspace needs <see cref="Untrusted(string, bool, string?)"/>, which knows the folder below it.</summary>
    /// <param name="folder">An existing folder, links already resolved.</param>
    /// <param name="isWorkspaceRoot">True for the workspace itself and the folders inside it (the strict rule), false for a folder above it.</param>
    public static string? Untrusted(string folder, bool isWorkspaceRoot) => Untrusted(folder, isWorkspaceRoot, child: null);

    /// <summary>As <see cref="Untrusted(string, bool)"/>, with the folder below this one on the path from the workspace (needed for a sticky folder above the workspace).</summary>
    /// <param name="folder">An existing folder, links already resolved.</param>
    /// <param name="isWorkspaceRoot">True for the workspace itself and the folders inside it, false for a folder above it.</param>
    /// <param name="child">The folder below <paramref name="folder"/> on the path to the workspace; null when there is none.</param>
    public static string? Untrusted(string folder, bool isWorkspaceRoot, string? child)
    {
        if (OperatingSystem.IsLinux())
        {
            return LinuxUntrusted(folder, isWorkspaceRoot, child);
        }

        if (OperatingSystem.IsWindows())
        {
            return WindowsUntrusted(folder, isWorkspaceRoot);
        }

        return UnixUntrusted(folder, isWorkspaceRoot);
    }

    // ---- Linux ----

    internal static uint EffectiveUserLinux() => Geteuid();

    internal static bool TryStatLinux(string path, out uint owner, out uint mode)
    {
        owner = 0;
        mode = 0;
        var buffer = new byte[256];
        try
        {
            // AT_FDCWD = -100, AT_SYMLINK_NOFOLLOW = 0x100, STATX_BASIC_STATS = 0x7ff.
            if (Statx(-100, path, 0x100, 0x7ff, buffer) != 0)
            {
                return false;
            }
        }
        catch (Exception error) when (error is DllNotFoundException or EntryPointNotFoundException)
        {
            return false;
        }

        // struct statx: stx_mask u32 @0, stx_uid u32 @20, stx_mode u16 @28 (the same on every architecture).
        var mask = BitConverter.ToUInt32(buffer, 0);
        if ((mask & StatxUid) == 0 || (mask & StatxMode) == 0)
        {
            return false;
        }

        owner = BitConverter.ToUInt32(buffer, 20);
        mode = BitConverter.ToUInt16(buffer, 28);
        return true;
    }

    private static string? LinuxUntrusted(string folder, bool isWorkspaceRoot, string? child)
    {
        if (!TryStatLinux(folder, out var owner, out var mode))
        {
            return CannotInspect;
        }

        var user = Geteuid();
        var writable = (mode & (GroupWrite | OtherWrite)) != 0;
        if (isWorkspaceRoot)
        {
            if (owner != user)
            {
                return WrongOwner;
            }

            return writable ? Writable : null;
        }

        if (owner != user && owner != 0)
        {
            return WrongOwner;
        }

        if (!writable)
        {
            return null;
        }

        if ((mode & Sticky) == 0)
        {
            return Writable;
        }

        if (child is null || !TryStatLinux(child, out var childOwner, out _))
        {
            return CannotInspect;
        }

        return childOwner == user || childOwner == 0 ? null : StickyChildForeign;
    }

    [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
    [LibraryImport("libc", EntryPoint = "statx", SetLastError = true, StringMarshalling = StringMarshalling.Utf8)]
    private static partial int Statx(int directoryDescriptor, string path, int flags, uint mask, [Out] byte[] buffer);

    [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
    [LibraryImport("libc", EntryPoint = "geteuid")]
    private static partial uint Geteuid();

    // ---- Other Unix (macOS, BSD): the mode only ----

    [UnsupportedOSPlatform("windows")]
    internal static string? UnixUntrusted(string folder, bool isWorkspaceRoot)
    {
        UnixFileMode mode;
        try
        {
            mode = File.GetUnixFileMode(folder);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or PlatformNotSupportedException)
        {
            return CannotInspect;
        }

        if ((mode & (UnixFileMode.GroupWrite | UnixFileMode.OtherWrite)) == 0)
        {
            return null;
        }

        return !isWorkspaceRoot && mode.HasFlag(UnixFileMode.StickyBit) ? null : Writable;
    }

    // ---- Windows ----

    [SupportedOSPlatform("windows")]
    private static string? WindowsUntrusted(string folder, bool isWorkspaceRoot)
    {
        try
        {
            var security = new DirectoryInfo(folder).GetAccessControl(AccessControlSections.Owner | AccessControlSections.Access);
            var owner = (security.GetOwner(typeof(SecurityIdentifier)) as SecurityIdentifier)?.Value;
            var entries = security.GetAccessRules(includeExplicit: true, includeInherited: true, typeof(SecurityIdentifier))
                .Cast<FileSystemAccessRule>()
                .Select(rule => new AclEntry(
                    rule.IdentityReference.Value,
                    rule.AccessControlType == AccessControlType.Allow,
                    rule.PropagationFlags.HasFlag(PropagationFlags.InheritOnly),
                    (int)rule.FileSystemRights))
                .ToList();
            return EvaluateAcl(owner, WindowsIdentity.GetCurrent().User?.Value, entries, isWorkspaceRoot);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidOperationException or PlatformNotSupportedException)
        {
            return CannotInspect;
        }
    }

    internal static string? EvaluateAcl(string? ownerSid, string? currentSid, IEnumerable<AclEntry> rules, bool isWorkspaceRoot)
    {
        if (!IsTrustedPrincipal(ownerSid, currentSid))
        {
            return WrongOwner;
        }

        var forbidden = isWorkspaceRoot ? RemoveOrReprotect | AddOrWrite : RemoveOrReprotect;
        foreach (var rule in rules)
        {
            // A deny entry takes nothing away from what an allow entry names, and an inherit-only entry (the CREATOR OWNER one among them)
            // grants nothing on the folder itself.
            if (!rule.Allow || rule.InheritOnly || IsTrustedPrincipal(rule.Sid, currentSid))
            {
                continue;
            }

            if ((rule.Rights & RemoveOrReprotect) != 0)
            {
                return AclChange;
            }

            if ((rule.Rights & forbidden) != 0)
            {
                return AclAdd;
            }
        }

        return null;
    }

    private static bool IsTrustedPrincipal(string? sid, string? currentSid) =>
        sid is not null && (string.Equals(sid, currentSid, StringComparison.OrdinalIgnoreCase) || TrustedSids.Contains(sid, StringComparer.OrdinalIgnoreCase));
}
