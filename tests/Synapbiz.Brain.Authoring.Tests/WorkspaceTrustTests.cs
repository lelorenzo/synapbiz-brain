using System.Security.AccessControl;
using System.Security.Principal;
using FluentAssertions;
using static Synapbiz.Brain.Authoring.Tests.Fixtures;

namespace Synapbiz.Brain.Authoring.Tests;

/// <summary>
/// Scan #16: the workspace and every folder above it may be changed only by the service's own account (or the administrators), so no
/// lower-trust process can swap a folder between the check and the use. The Unix tests build real folders and change their modes; the
/// Windows rules are tested twice: on the access rules themselves (everywhere, with rules built in memory) and on a real folder (Windows only).
/// There is no skip facility in xunit 2.9.2 and the repository has no Windows-only pattern, so a test of one platform returns at once on the others.
/// </summary>
public sealed class WorkspaceTrustTests : IDisposable
{
    private const string Prefix = "The workspace folder or a folder above it can be changed by another account: ";
    private const UnixFileMode Private = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute;
    private const UnixFileMode Everything = Private | UnixFileMode.GroupRead | UnixFileMode.GroupWrite | UnixFileMode.GroupExecute | UnixFileMode.OtherRead | UnixFileMode.OtherWrite | UnixFileMode.OtherExecute;
    private const UnixFileMode GroupWritable = Private | UnixFileMode.GroupRead | UnixFileMode.GroupWrite | UnixFileMode.GroupExecute | UnixFileMode.OtherRead | UnixFileMode.OtherExecute;

    private readonly string top = Path.Combine(Path.GetTempPath(), "brain-trust-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(top))
        {
            if (!OperatingSystem.IsWindows())
            {
                foreach (var folder in Directory.EnumerateDirectories(top, "*", SearchOption.AllDirectories).Append(top))
                {
                    File.SetUnixFileMode(folder, Everything);
                }
            }

            Directory.Delete(top, recursive: true);
        }
    }

    // top/parent/workspace, each private to this account.
    [System.Runtime.Versioning.UnsupportedOSPlatform("windows")]
    private (string Parent, string Workspace) Tree()
    {
        var parent = Path.Combine(top, "parent");
        var workspace = Path.Combine(parent, "workspace");
        _ = Directory.CreateDirectory(workspace);
        File.SetUnixFileMode(top, Private);
        File.SetUnixFileMode(parent, Private);
        File.SetUnixFileMode(workspace, Private);
        return (parent, workspace);
    }

    private static Action Opens(string folder) => () => _ = new FileAuthoringStore(folder);

    private static void Refuses(string folder) =>
        Opens(folder).Should().Throw<AuthoringStoreException>().Which.Message.Should().StartWith(Prefix);

    [Fact]
    public void A_private_workspace_under_private_folders_opens()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        var (_, workspace) = Tree();
        Opens(workspace).Should().NotThrow();
    }

    [Theory]
    [InlineData("flows", DocumentKind.Flow)]
    [InlineData("rules", DocumentKind.Rule)]
    public void An_approved_folder_another_account_can_write_is_refused_for_listing_and_reading(string folder, DocumentKind kind)
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        var (_, workspace) = Tree();
        var approved = Path.Combine(workspace, folder);
        _ = Directory.CreateDirectory(approved, Private);
        File.WriteAllText(Path.Combine(approved, "x.json"), "{}");
        var store = new FileAuthoringStore(workspace);
        store.ReadApproved(kind, "x").Should().Be("{}");
        File.SetUnixFileMode(approved, Everything);

        ((Action)(() => store.ListApproved(kind))).Should().Throw<AuthoringStoreException>().Which.Message.Should().StartWith(Prefix);
        ((Action)(() => store.ReadApproved(kind, "x"))).Should().Throw<AuthoringStoreException>().Which.Message.Should().StartWith(Prefix);
    }

    [Fact]
    public void Folders_the_store_creates_are_private_whatever_the_umask_so_the_next_use_still_opens()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        var (_, workspace) = Tree();
        var store = new FileAuthoringStore(workspace);
        store.WriteDraft(DocumentKind.Flow, "x", new StoredDraft(NoteWait, null, []));
        store.WriteProposal("p", "{}");

        File.GetUnixFileMode(Path.Combine(workspace, "drafts")).Should().Be(Private);
        File.GetUnixFileMode(Path.Combine(workspace, "proposals")).Should().Be(Private);
        ((Action)(() => store.WriteDraft(DocumentKind.Flow, "y", new StoredDraft(NoteWait, null, [])))).Should().NotThrow();
    }

    [Theory]
    [InlineData(UnixFileMode.GroupWrite)]
    [InlineData(UnixFileMode.OtherWrite)]
    [InlineData(UnixFileMode.GroupWrite | UnixFileMode.OtherWrite)]
    public void A_workspace_that_the_group_or_everyone_can_write_is_refused(UnixFileMode extra)
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        var (_, workspace) = Tree();
        File.SetUnixFileMode(workspace, Private | UnixFileMode.GroupRead | UnixFileMode.GroupExecute | extra);
        Refuses(workspace);
    }

    [Fact]
    public void A_workspace_of_mode_0777_and_one_of_mode_0775_are_refused()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        var (_, workspace) = Tree();
        File.SetUnixFileMode(workspace, Everything);
        Refuses(workspace);
        File.SetUnixFileMode(workspace, GroupWritable);
        Refuses(workspace);
    }

    [Fact]
    public void A_folder_above_that_anyone_can_write_without_the_sticky_bit_is_refused()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        var (parent, workspace) = Tree();
        File.SetUnixFileMode(parent, Everything);
        Refuses(workspace);
        File.SetUnixFileMode(parent, GroupWritable);
        Refuses(workspace);
    }

    [Fact]
    public void A_folder_above_that_anyone_can_write_opens_with_the_sticky_bit_when_the_folder_below_is_ours()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        var (parent, workspace) = Tree();
        File.SetUnixFileMode(parent, Everything | UnixFileMode.StickyBit);
        Opens(workspace).Should().NotThrow();
    }

    [Fact]
    public void A_distant_ancestor_is_checked_too()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        var (_, workspace) = Tree();
        File.SetUnixFileMode(top, Everything);
        Refuses(workspace);
    }

    [Fact]
    public void A_subfolder_of_the_workspace_that_anyone_can_write_is_refused_when_it_is_listed()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        var (_, workspace) = Tree();
        var store = new FileAuthoringStore(workspace);
        store.WriteDraft(DocumentKind.Flow, "x", new StoredDraft(NoteWait, null, []));
        store.ListDrafts(DocumentKind.Flow).Should().Contain("x");
        File.SetUnixFileMode(Path.Combine(workspace, "drafts"), Everything);
        ((Action)(() => store.ListDrafts(DocumentKind.Flow))).Should().Throw<AuthoringStoreException>().Which.Message.Should().StartWith(Prefix);
        ((Action)(() => store.WriteDraft(DocumentKind.Flow, "y", new StoredDraft(NoteWait, null, [])))).Should().Throw<AuthoringStoreException>().Which.Message.Should().StartWith(Prefix);
    }

    [Fact]
    public void A_proposals_folder_that_anyone_can_write_is_refused()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        var (_, workspace) = Tree();
        var store = new FileAuthoringStore(workspace);
        _ = store.WriteProposal("first", "{}");
        File.SetUnixFileMode(Path.Combine(workspace, "proposals"), Everything);
        ((Action)(() => store.ListProposals())).Should().Throw<AuthoringStoreException>().Which.Message.Should().StartWith(Prefix);
    }

    // Another owner can be made only by an account that may chown, that is root; the tests return at once for anyone else.
    private const uint ForeignUser = 65534;

    private static bool CanGiveAway() => OperatingSystem.IsLinux() && WorkspaceTrust.EffectiveUserLinux() == 0;

    private static void GiveAway(string folder)
    {
        using var chown = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("chown", [ForeignUser.ToString(System.Globalization.CultureInfo.InvariantCulture), folder]) { UseShellExecute = false })!;
        chown.WaitForExit();
        chown.ExitCode.Should().Be(0);
    }

    [Fact]
    public void A_workspace_owned_by_another_account_is_refused_even_when_nobody_else_can_write_it()
    {
        if (OperatingSystem.IsWindows() || !CanGiveAway())
        {
            return;
        }

        var (_, workspace) = Tree();
        GiveAway(workspace);
        Refuses(workspace);
    }

    [Fact]
    public void A_folder_above_that_belongs_to_another_account_is_refused_even_when_it_is_private()
    {
        if (OperatingSystem.IsWindows() || !CanGiveAway())
        {
            return;
        }

        var (parent, workspace) = Tree();
        GiveAway(parent);
        Refuses(workspace);
    }

    [Fact]
    public void A_sticky_folder_above_is_trusted_only_for_a_folder_below_it_that_is_ours_or_the_administrators()
    {
        if (OperatingSystem.IsWindows() || !CanGiveAway())
        {
            return;
        }

        // Asked directly: through the constructor the folder below has always been checked itself first.
        var (parent, workspace) = Tree();
        File.SetUnixFileMode(parent, Everything | UnixFileMode.StickyBit);
        WorkspaceTrust.Untrusted(parent, isWorkspaceRoot: false, child: workspace).Should().BeNull();
        WorkspaceTrust.Untrusted(parent, isWorkspaceRoot: false, child: null).Should().NotBeNullOrWhiteSpace("the folder below is unknown");
        WorkspaceTrust.Untrusted(parent, isWorkspaceRoot: false, child: Path.Combine(top, "missing")).Should().NotBeNullOrWhiteSpace();
        GiveAway(workspace);
        WorkspaceTrust.Untrusted(parent, isWorkspaceRoot: false, child: workspace).Should().NotBeNullOrWhiteSpace();
    }

    [Fact]
    public void A_subfolder_that_belongs_to_another_account_is_refused()
    {
        if (OperatingSystem.IsWindows() || !CanGiveAway())
        {
            return;
        }

        var (_, workspace) = Tree();
        var store = new FileAuthoringStore(workspace);
        _ = store.WriteProposal("first", "{}");
        GiveAway(Path.Combine(workspace, "proposals"));
        ((Action)(() => store.ListProposals())).Should().Throw<AuthoringStoreException>().Which.Message.Should().StartWith(Prefix);
    }

    [Fact]
    public void On_the_other_Unix_systems_the_mode_alone_decides()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        var (parent, workspace) = Tree();
        WorkspaceTrust.UnixUntrusted(workspace, isWorkspaceRoot: true).Should().BeNull();
        File.SetUnixFileMode(workspace, Private | UnixFileMode.GroupWrite);
        WorkspaceTrust.UnixUntrusted(workspace, isWorkspaceRoot: true).Should().NotBeNullOrWhiteSpace();
        File.SetUnixFileMode(workspace, Private | UnixFileMode.OtherWrite);
        WorkspaceTrust.UnixUntrusted(workspace, isWorkspaceRoot: true).Should().NotBeNullOrWhiteSpace();
        File.SetUnixFileMode(workspace, Everything | UnixFileMode.StickyBit);
        WorkspaceTrust.UnixUntrusted(workspace, isWorkspaceRoot: true).Should().NotBeNullOrWhiteSpace("a sticky workspace is still writable by others");

        File.SetUnixFileMode(parent, Everything);
        WorkspaceTrust.UnixUntrusted(parent, isWorkspaceRoot: false).Should().NotBeNullOrWhiteSpace();
        File.SetUnixFileMode(parent, Everything | UnixFileMode.StickyBit);
        WorkspaceTrust.UnixUntrusted(parent, isWorkspaceRoot: false).Should().BeNull();
        File.SetUnixFileMode(parent, Private | UnixFileMode.GroupRead | UnixFileMode.GroupExecute);
        WorkspaceTrust.UnixUntrusted(parent, isWorkspaceRoot: false).Should().BeNull();
        WorkspaceTrust.UnixUntrusted(Path.Combine(top, "missing"), isWorkspaceRoot: false).Should().Contain("inspected");
    }

    [Fact]
    public void The_reason_names_neither_a_path_nor_an_account()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        var (_, workspace) = Tree();
        File.SetUnixFileMode(workspace, Everything);
        var reason = WorkspaceTrust.Untrusted(workspace, isWorkspaceRoot: true);
        reason.Should().NotBeNullOrWhiteSpace();
        reason.Should().NotContain(workspace).And.NotContain(Environment.UserName).And.NotContain(Path.DirectorySeparatorChar.ToString());
    }

    [Fact]
    public void A_folder_that_cannot_be_inspected_is_untrusted()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        WorkspaceTrust.Untrusted(Path.Combine(top, "missing"), isWorkspaceRoot: true).Should().Contain("inspected");
    }

    [Fact]
    public void On_Linux_the_owner_and_mode_that_statx_reads_match_what_the_runtime_reads()
    {
        if (!OperatingSystem.IsLinux())
        {
            return;
        }

        var (_, workspace) = Tree();
        File.SetUnixFileMode(workspace, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute | UnixFileMode.GroupRead | UnixFileMode.GroupExecute);
        foreach (var folder in new[] { workspace, Path.GetTempPath().TrimEnd('/'), "/" })
        {
            WorkspaceTrust.TryStatLinux(folder, out _, out var mode).Should().BeTrue(folder);
            (mode & 0xFFF).Should().Be((uint)File.GetUnixFileMode(folder), folder);
        }

        WorkspaceTrust.TryStatLinux(workspace, out var ours, out _).Should().BeTrue();
        ours.Should().Be(WorkspaceTrust.EffectiveUserLinux());
        WorkspaceTrust.TryStatLinux("/", out var rootOwner, out _).Should().BeTrue();
        rootOwner.Should().Be(0u);
        WorkspaceTrust.TryStatLinux(Path.Combine(top, "missing"), out _, out _).Should().BeFalse();
    }

    // ---- The Windows rules, on access rules built in memory (they run on every platform). ----

    // The bits of FileSystemRights, spelled as numbers: the enum members are marked Windows-only, though the values are plain data.
    private static class Rights
    {
        public const int Delete = 0x10000;
        public const int ChangePermissions = 0x40000;
        public const int TakeOwnership = 0x80000;
        public const int DeleteSubdirectoriesAndFiles = 0x40;
        public const int CreateFiles = 0x2;
        public const int CreateDirectories = 0x4;
        public const int WriteExtendedAttributes = 0x10;
        public const int WriteAttributes = 0x100;
        public const int ListDirectory = 0x1;
        public const int ReadPermissions = 0x20000;
        public const int ReadAndExecute = 0x1200A9;
        public const int Modify = 0x1301BF;
        public const int FullControl = 0x1F01FF;
    }

    private const string Me = "S-1-5-21-1111-2222-3333-1001";
    private const string Administrators = "S-1-5-32-544";
    private const string System_ = "S-1-5-18";
    private const string Installer = "S-1-5-80-956008885-3418522649-1831038044-1853292631-2271478464";
    private const string CreatorOwner = "S-1-3-0";
    private const string Everyone = "S-1-1-0";
    private const string Authenticated = "S-1-5-11";
    private const string Stranger = "S-1-5-21-1111-2222-3333-2002";

    private static AclEntry Allow(string who, int rights, bool inheritOnly = false, bool allow = true) => new(who, allow, inheritOnly, rights);

    private static List<AclEntry> Own() =>
    [
        Allow(Me, Rights.FullControl),
        Allow(Administrators, Rights.FullControl),
        Allow(System_, Rights.FullControl),
    ];

    private static string? Acl(string? owner, IEnumerable<AclEntry> rules, bool isWorkspaceRoot) =>
        WorkspaceTrust.EvaluateAcl(owner, Me, rules, isWorkspaceRoot);

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Windows_a_folder_that_only_this_account_the_administrators_and_the_system_control_is_trusted(bool isWorkspaceRoot) =>
        Acl(Me, Own(), isWorkspaceRoot).Should().BeNull();

    [Fact]
    public void Windows_the_administrators_and_the_installer_may_own_a_folder()
    {
        Acl(Administrators, Own(), true).Should().BeNull();
        Acl(System_, Own(), true).Should().BeNull();
        Acl(Installer, [.. Own(), Allow(Installer, Rights.FullControl)], true).Should().BeNull();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Windows_a_folder_owned_by_another_account_is_untrusted(bool isWorkspaceRoot)
    {
        Acl(Stranger, Own(), isWorkspaceRoot).Should().NotBeNullOrWhiteSpace();
        Acl(null, Own(), isWorkspaceRoot).Should().NotBeNullOrWhiteSpace();
        Acl(Everyone, Own(), isWorkspaceRoot).Should().NotBeNullOrWhiteSpace();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Windows_everyone_with_modify_is_untrusted(bool isWorkspaceRoot) =>
        Acl(Me, [.. Own(), Allow(Everyone, Rights.Modify)], isWorkspaceRoot).Should().NotBeNullOrWhiteSpace();

    [Theory]
    [InlineData(Rights.Delete)]
    [InlineData(Rights.ChangePermissions)]
    [InlineData(Rights.TakeOwnership)]
    [InlineData(Rights.DeleteSubdirectoriesAndFiles)]
    public void Windows_another_principal_that_can_remove_or_reprotect_the_folder_is_untrusted_on_every_level(int right)
    {
        Acl(Me, [.. Own(), Allow(Authenticated, Rights.ReadAndExecute | right)], true).Should().NotBeNullOrWhiteSpace();
        Acl(Me, [.. Own(), Allow(Authenticated, Rights.ReadAndExecute | right)], false).Should().NotBeNullOrWhiteSpace();
    }

    [Theory]
    [InlineData(Rights.CreateFiles)]
    [InlineData(Rights.CreateDirectories)]
    [InlineData(Rights.WriteAttributes)]
    [InlineData(Rights.WriteExtendedAttributes)]
    public void Windows_another_principal_that_can_add_to_the_workspace_is_untrusted_but_may_add_above_it(int right)
    {
        var rules = new List<AclEntry>([.. Own(), Allow(Authenticated, Rights.ReadAndExecute | right)]);
        Acl(Me, rules, true).Should().NotBeNullOrWhiteSpace();
        Acl(Me, rules, false).Should().BeNull();
    }

    [Fact]
    public void Windows_reading_and_listing_is_trusted_for_anyone()
    {
        var rules = new List<AclEntry>([.. Own(), Allow(Everyone, Rights.ReadAndExecute), Allow(Authenticated, Rights.ListDirectory | Rights.ReadPermissions)]);
        Acl(Me, rules, true).Should().BeNull();
    }

    [Fact]
    public void Windows_a_rule_that_only_passes_to_children_grants_nothing_on_the_folder_itself()
    {
        Acl(Me, [.. Own(), Allow(Everyone, Rights.FullControl, inheritOnly: true)], true).Should().BeNull();
        Acl(Me, [.. Own(), Allow(CreatorOwner, Rights.FullControl, inheritOnly: true)], true).Should().BeNull();
    }

    [Fact]
    public void Windows_a_denial_is_not_a_grant()
    {
        Acl(Me, [.. Own(), Allow(Everyone, Rights.FullControl, allow: false)], true).Should().BeNull();
    }

    [Fact]
    public void Windows_the_real_acl_of_a_private_folder_is_trusted_and_one_that_everyone_can_modify_is_not()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        var workspace = Path.Combine(top, "workspace");
        _ = Directory.CreateDirectory(workspace);
        Opens(workspace).Should().NotThrow();

        var info = new DirectoryInfo(workspace);
        var security = info.GetAccessControl();
        security.AddAccessRule(new FileSystemAccessRule(new SecurityIdentifier(WellKnownSidType.WorldSid, null), FileSystemRights.Modify, InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit, PropagationFlags.None, AccessControlType.Allow));
        info.SetAccessControl(security);
        Refuses(workspace);
    }

    [Fact]
    public void Windows_a_folder_above_may_let_everyone_create_folders_but_not_the_workspace()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        var parent = Path.Combine(top, "parent");
        var workspace = Path.Combine(parent, "workspace");
        _ = Directory.CreateDirectory(workspace);
        var info = new DirectoryInfo(parent);
        var security = info.GetAccessControl();
        security.AddAccessRule(new FileSystemAccessRule(new SecurityIdentifier(WellKnownSidType.WorldSid, null), FileSystemRights.CreateDirectories, InheritanceFlags.None, PropagationFlags.None, AccessControlType.Allow));
        info.SetAccessControl(security);
        Opens(workspace).Should().NotThrow();

        var inner = new DirectoryInfo(workspace);
        var innerSecurity = inner.GetAccessControl();
        innerSecurity.AddAccessRule(new FileSystemAccessRule(new SecurityIdentifier(WellKnownSidType.WorldSid, null), FileSystemRights.CreateDirectories, InheritanceFlags.None, PropagationFlags.None, AccessControlType.Allow));
        inner.SetAccessControl(innerSecurity);
        Refuses(workspace);
    }
}
