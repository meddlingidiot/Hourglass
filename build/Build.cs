using System;
using Fallout.Common;
using Fallout.Solutions;
using Automation.Fallout.Components;
using Automation.Fallout.Components.Components;
using Automation.Fallout.Components.DefaultBuilds;
using Automation.Fallout.Components.Parameters;

/// <summary>
/// Build configuration for VelopackBuild
/// </summary>

public class Build : GitHubActionsBuild, IShowVersion, IClean, ICompile, IRestore, IRunUnitTests, IRunIntegrationTests, IGenerateCoverageReport, ITest, IUpdateChangelog, IVelopack, ITagRelease, IAnnounceRelease, ICreateGitHubRelease
{

    public static int Main()
    {
        // For a pull request AppVeyor puts the merged code on a local "main", and GitVersion then
        // moves to the pull request's own branch. It takes that move for a bug of its own and stops
        // the build, unless it is told to carry on.
        if (Environment.GetEnvironmentVariable("APPVEYOR_PULL_REQUEST_NUMBER") is { Length: > 0 })
            Environment.SetEnvironmentVariable("IGNORE_NORMALISATION_GIT_HEAD_MOVE", "1");

        return Execute<Build>(y => ((IVelopack)y).ReleaseVelopack);
    }

    string IHasVelopack.VelopackProjectName => "Hourglass";
    string IHasVelopack.VelopackIconPath => @"Hourglass\Assets\MeddlingIdiot.ico";
    int IHasTests.MinCoverageThreshold => 20;

    // Automation.Fallout.Components defaults these to AFTR's staftrinstallers, which this project has
    // no access to. Every MeddlingIdiot installer lives in meddlingidiotinstallers; the Nuke-era
    // library defaulted there, and the migration to Fallout silently moved the destination.
    // Without these the SAS token is sent to the wrong account and Azure rejects it with
    // AuthenticationFailed (403) — which reads like a missing token but is a mismatched one
    string IHasVelopack.AzureBlobAccount => "meddlingidiotinstallers";
    string IHasVelopack.AzureBlobEndpoint => "https://meddlingidiotinstallers.blob.core.windows.net";
}
