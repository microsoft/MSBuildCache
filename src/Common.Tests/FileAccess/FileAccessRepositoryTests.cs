// Copyright (c) Microsoft. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System;
using System.Collections.Generic;
using System.IO;
using Microsoft.Build.Execution;
using Microsoft.Build.Experimental.FileAccess;
using Microsoft.MSBuildCache.FileAccess;
using Microsoft.MSBuildCache.Tests.Mocks;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Microsoft.MSBuildCache.Tests.FileAccess;

[TestClass]
public sealed class FileAccessRepositoryTests
{
#pragma warning disable CS8618 // Non-nullable field must contain a non-null value when exiting constructor. Justification: Always set by MSTest.
    public TestContext TestContext { get; set; }
#pragma warning restore CS8618 // Non-nullable field must contain a non-null value when exiting constructor.

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void FilePatternMatchUsesConfiguredLogLevel(bool logAsMessage)
    {
        string testDirectory = CreateTestDirectory();
        string lateAccessPath = Path.Combine(testDirectory, "late-access.txt");
        PluginSettings settings = CreateSettings(
            testDirectory,
            new Dictionary<string, string>
            {
                [nameof(PluginSettings.AllowFileAccessAfterProjectFinishFilePatterns)] = lateAccessPath,
                [nameof(PluginSettings.LogAllowFileAccessAfterProjectFinishMatchesAsMessages)] = logAsMessage.ToString(),
            });

        MockPluginLogger logger = new();
        using FileAccessRepository repository = new(logger, settings);
        NodeContext nodeContext = CreateNodeContext(testDirectory);

        _ = repository.FinishProject(nodeContext);
        repository.AddFileAccess(nodeContext, CreateFileAccess(lateAccessPath));

        Assert.AreEqual(0, repository.LateAccessCount);
        Assert.HasCount(1, logger.LogEntries);
        Assert.AreEqual(logAsMessage ? PluginLogLevel.Message : PluginLogLevel.Warning, logger.LogEntries[0].LogLevel);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void ProcessPatternMatchUsesConfiguredLogLevel(bool logAsMessage)
    {
        string testDirectory = CreateTestDirectory();
        string processPath = Path.Combine(testDirectory, "detached.exe");
        PluginSettings settings = CreateSettings(
            testDirectory,
            new Dictionary<string, string>
            {
                [nameof(PluginSettings.AllowFileAccessAfterProjectFinishProcessPatterns)] = processPath,
                [nameof(PluginSettings.LogAllowFileAccessAfterProjectFinishMatchesAsMessages)] = logAsMessage.ToString(),
            });

        MockPluginLogger logger = new();
        using FileAccessRepository repository = new(logger, settings);
        NodeContext nodeContext = CreateNodeContext(testDirectory);

        repository.AddFileAccess(nodeContext, CreateProcessAccess(processPath));
        _ = repository.FinishProject(nodeContext);
        repository.AddFileAccess(nodeContext, CreateFileAccess(Path.Combine(testDirectory, "other.txt")));

        Assert.AreEqual(0, repository.LateAccessCount);
        Assert.HasCount(1, logger.LogEntries);
        Assert.AreEqual(logAsMessage ? PluginLogLevel.Message : PluginLogLevel.Warning, logger.LogEntries[0].LogLevel);
    }

    [TestMethod]
    public void LateAccessesAreAnErrorOnceThenMessages()
    {
        string testDirectory = CreateTestDirectory();
        MockPluginLogger logger = new();
        using FileAccessRepository repository = new(logger, CreateSettings(testDirectory, new Dictionary<string, string>()));
        NodeContext nodeContext = CreateNodeContext(testDirectory);

        _ = repository.FinishProject(nodeContext);
        repository.AddFileAccess(nodeContext, CreateFileAccess(Path.Combine(testDirectory, "a.csproj"), RequestedAccess.Read, error: 0));
        repository.AddFileAccess(nodeContext, CreateFileAccess(Path.Combine(testDirectory, "b.csproj"), RequestedAccess.Probe, error: 0));

        Assert.HasCount(2, logger.LogEntries);
        Assert.AreEqual(PluginLogLevel.Error, logger.LogEntries[0].LogLevel);
        Assert.AreEqual(PluginLogLevel.Message, logger.LogEntries[1].LogLevel);
        Assert.AreEqual(2, repository.LateAccessCount);
    }

    [TestMethod]
    public void LateWriteIsAnError()
    {
        string testDirectory = CreateTestDirectory();
        MockPluginLogger logger = new();
        using FileAccessRepository repository = new(logger, CreateSettings(testDirectory, new Dictionary<string, string>()));
        NodeContext nodeContext = CreateNodeContext(testDirectory);

        _ = repository.FinishProject(nodeContext);
        repository.AddFileAccess(nodeContext, CreateFileAccess(Path.Combine(testDirectory, "out.dll"), RequestedAccess.Write, error: 0));

        Assert.HasCount(1, logger.LogEntries);
        Assert.AreEqual(PluginLogLevel.Error, logger.LogEntries[0].LogLevel);
        Assert.AreEqual(1, repository.LateAccessCount);
    }

    [TestMethod]
    public void LateFailedWriteIsAnError()
    {
        string testDirectory = CreateTestDirectory();
        MockPluginLogger logger = new();
        using FileAccessRepository repository = new(logger, CreateSettings(testDirectory, new Dictionary<string, string>()));
        NodeContext nodeContext = CreateNodeContext(testDirectory);

        _ = repository.FinishProject(nodeContext);
        repository.AddFileAccess(nodeContext, CreateFileAccess(Path.Combine(testDirectory, "out.dll"), RequestedAccess.Write, error: 5));

        Assert.HasCount(1, logger.LogEntries);
        Assert.AreEqual(PluginLogLevel.Error, logger.LogEntries[0].LogLevel);
        Assert.AreEqual(1, repository.LateAccessCount);
    }

    [TestMethod]
    public void LateProcessExitIsAWarning()
    {
        string testDirectory = CreateTestDirectory();
        MockPluginLogger logger = new();
        using FileAccessRepository repository = new(logger, CreateSettings(testDirectory, new Dictionary<string, string>()));
        NodeContext nodeContext = CreateNodeContext(testDirectory);

        _ = repository.FinishProject(nodeContext);
        repository.AddProcess(
            nodeContext,
            new ProcessData(Path.Combine(testDirectory, "detached.exe"), 123, 1, DateTime.UtcNow, DateTime.UtcNow, 0));

        Assert.HasCount(1, logger.LogEntries);
        Assert.AreEqual(PluginLogLevel.Warning, logger.LogEntries[0].LogLevel);
    }

    [TestMethod]
    public void LateProcessStartMatchingProcessPatternIsAllowed()
    {
        string testDirectory = CreateTestDirectory();
        string processPath = Path.Combine(testDirectory, "detached.exe");
        PluginSettings settings = CreateSettings(
            testDirectory,
            new Dictionary<string, string>
            {
                [nameof(PluginSettings.AllowFileAccessAfterProjectFinishProcessPatterns)] = processPath,
            });

        MockPluginLogger logger = new();
        using FileAccessRepository repository = new(logger, settings);
        NodeContext nodeContext = CreateNodeContext(testDirectory);

        // The process starts after the project finished: its start and its accesses match the process pattern.
        _ = repository.FinishProject(nodeContext);
        repository.AddFileAccess(nodeContext, CreateProcessAccess(processPath));
        repository.AddFileAccess(nodeContext, CreateFileAccess(Path.Combine(testDirectory, "other.txt")));

        Assert.AreEqual(0, repository.LateAccessCount);
        Assert.HasCount(2, logger.LogEntries);
        Assert.AreEqual(PluginLogLevel.Warning, logger.LogEntries[0].LogLevel);
        Assert.AreEqual(PluginLogLevel.Warning, logger.LogEntries[1].LogLevel);
    }

    [TestMethod]
    public void LateAccessAfterDisposeIsCounted()
    {
        string testDirectory = CreateTestDirectory();
        MockPluginLogger logger = new();
        FileAccessRepository repository = new(logger, CreateSettings(testDirectory, new Dictionary<string, string>()));
        NodeContext nodeContext = CreateNodeContext(testDirectory);

        _ = repository.FinishProject(nodeContext);
        repository.Dispose();
        repository.AddFileAccess(nodeContext, CreateFileAccess(Path.Combine(testDirectory, "a.csproj"), RequestedAccess.Read, error: 0));

        Assert.AreEqual(1, repository.LateAccessCount);
        Assert.HasCount(1, logger.LogEntries);
        Assert.AreEqual(PluginLogLevel.Error, logger.LogEntries[0].LogLevel);

        // The node's log is kept as it was, not recreated.
        string[] logLines = File.ReadAllLines(Path.Combine(nodeContext.LogDirectory, "fileAccesses.log"));
        Assert.AreEqual("Project finished", logLines[logLines.Length - 1]);
    }

    [TestMethod]
    public void LateProcessStartNotMatchingAnyPatternIsAnError()
    {
        string testDirectory = CreateTestDirectory();
        MockPluginLogger logger = new();
        using FileAccessRepository repository = new(logger, CreateSettings(testDirectory, new Dictionary<string, string>()));
        NodeContext nodeContext = CreateNodeContext(testDirectory);

        _ = repository.FinishProject(nodeContext);
        repository.AddFileAccess(nodeContext, CreateProcessAccess(Path.Combine(testDirectory, "detached.exe")));
        repository.AddFileAccess(nodeContext, CreateFileAccess(Path.Combine(testDirectory, "other.txt"), RequestedAccess.Read, error: 0));

        Assert.AreEqual(2, repository.LateAccessCount);
        Assert.AreEqual(PluginLogLevel.Error, logger.LogEntries[0].LogLevel);
    }

    [TestMethod]
    public void AllowedLateProcessStartAfterDisposeDoesNotWriteTheClosedLog()
    {
        string testDirectory = CreateTestDirectory();
        string processPath = Path.Combine(testDirectory, "detached.exe");
        PluginSettings settings = CreateSettings(
            testDirectory,
            new Dictionary<string, string>
            {
                [nameof(PluginSettings.AllowFileAccessAfterProjectFinishProcessPatterns)] = processPath,
            });

        MockPluginLogger logger = new();
        FileAccessRepository repository = new(logger, settings);
        NodeContext nodeContext = CreateNodeContext(testDirectory);

        _ = repository.FinishProject(nodeContext);
        repository.Dispose();
        repository.AddFileAccess(nodeContext, CreateProcessAccess(processPath));

        Assert.AreEqual(0, repository.LateAccessCount);
        Assert.HasCount(1, logger.LogEntries);
        Assert.AreEqual(PluginLogLevel.Warning, logger.LogEntries[0].LogLevel);
        string[] logLines = File.ReadAllLines(Path.Combine(nodeContext.LogDirectory, "fileAccesses.log"));
        Assert.AreEqual("Project finished", logLines[logLines.Length - 1]);
    }

    [TestMethod]
    public void AllowedLateAccessAfterDisposeDoesNotWriteTheClosedLog()
    {
        string testDirectory = CreateTestDirectory();
        string lateAccessPath = Path.Combine(testDirectory, "late-access.txt");
        PluginSettings settings = CreateSettings(
            testDirectory,
            new Dictionary<string, string>
            {
                [nameof(PluginSettings.AllowFileAccessAfterProjectFinishFilePatterns)] = lateAccessPath,
            });

        MockPluginLogger logger = new();
        FileAccessRepository repository = new(logger, settings);
        NodeContext nodeContext = CreateNodeContext(testDirectory);

        _ = repository.FinishProject(nodeContext);
        repository.Dispose();
        repository.AddFileAccess(nodeContext, CreateFileAccess(lateAccessPath, RequestedAccess.Read, error: 0));
        repository.AddProcess(
            nodeContext,
            new ProcessData(Path.Combine(testDirectory, "detached.exe"), 123, 1, DateTime.UtcNow, DateTime.UtcNow, 0));

        Assert.AreEqual(0, repository.LateAccessCount);
        Assert.HasCount(2, logger.LogEntries);
        Assert.AreEqual(PluginLogLevel.Warning, logger.LogEntries[0].LogLevel);
        Assert.AreEqual(PluginLogLevel.Warning, logger.LogEntries[1].LogLevel);
        string[] logLines = File.ReadAllLines(Path.Combine(nodeContext.LogDirectory, "fileAccesses.log"));
        Assert.AreEqual("Project finished", logLines[logLines.Length - 1]);
    }

    [TestMethod]
    public void AccessOfANewNodeAfterDisposeIsCountedWithoutALog()
    {
        string testDirectory = CreateTestDirectory();
        MockPluginLogger logger = new();
        FileAccessRepository repository = new(logger, CreateSettings(testDirectory, new Dictionary<string, string>()));
        NodeContext nodeContext = CreateNodeContext(testDirectory);

        repository.Dispose();
        repository.AddFileAccess(nodeContext, CreateFileAccess(Path.Combine(testDirectory, "a.csproj"), RequestedAccess.Read, error: 0));

        Assert.AreEqual(1, repository.LateAccessCount);
        Assert.IsFalse(File.Exists(Path.Combine(nodeContext.LogDirectory, "fileAccesses.log")));
    }

    private string CreateTestDirectory()
    {
        string testDirectory = Path.Combine(
            TestContext.TestResultsDirectory!,
            nameof(FileAccessRepositoryTests),
            Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(testDirectory);
        return testDirectory;
    }

    private static PluginSettings CreateSettings(string repoRoot, Dictionary<string, string> settings)
        => PluginSettings.Create<PluginSettings>(
            settings,
            NullPluginLogger.Instance,
            repoRoot,
            supportsProbeAndEnumerationCapture: true);

    private static NodeContext CreateNodeContext(string testDirectory)
    {
        string projectPath = Path.Combine(testDirectory, "p.proj");
        File.WriteAllText(projectPath, "<Project />");
        ProjectInstance projectInstance = new(projectPath);

        return new NodeContext(
            testDirectory,
            projectInstance,
            Array.Empty<NodeContext>(),
            "p",
            new Dictionary<string, string>(),
            Array.Empty<string>(),
            referenceAssemblyRelativePath: null,
            new HashSet<string>(StringComparer.OrdinalIgnoreCase));
    }

    private static FileAccessData CreateFileAccess(string path)
        => CreateFileAccess(path, RequestedAccess.Read, error: 1);

    private static FileAccessData CreateFileAccess(string path, RequestedAccess requestedAccess, uint error)
        => new(
            ReportedFileOperation.CreateFile,
            requestedAccess,
            processId: 123,
            id: 0,
            correlationId: 0,
            error,
            (requestedAccess & RequestedAccess.Write) != 0 ? DesiredAccess.GENERIC_WRITE : DesiredAccess.GENERIC_READ,
            FlagsAndAttributes.FILE_ATTRIBUTE_NORMAL,
            path,
            processArgs: null,
            isAnAugmentedFileAccess: false);

    private static FileAccessData CreateProcessAccess(string path)
        => new(
            ReportedFileOperation.Process,
            RequestedAccess.None,
            processId: 123,
            id: 0,
            correlationId: 0,
            error: 0,
            desiredAccess: 0,
            flagsAndAttributes: 0,
            path,
            processArgs: null,
            isAnAugmentedFileAccess: false);
}
