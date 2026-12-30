using Trasto.Pet;
using Xunit;

namespace Trasto.Pet.Tests;

public sealed class TestCommandTests
{
    [Theory]
    [InlineData("not-a-project.csproj")]
    [InlineData(@"\\server\share\fake.csproj")]
    [InlineData(@"C:\missing\file.bat")]
    [InlineData("https://example.com/run.csproj")]
    public void NoArbitraryCommandOrRemotePath(string path)
        =>Assert.Throws<InvalidDataException>(()=>new TestCommand(path));

    [Fact]
    public async Task DeniedCommandSpawnsNothingAndPreservesArguments()
    {
        var dir=Directory.CreateTempSubdirectory("trasto project & ");
        string file=Path.Combine(dir.FullName,"x & y.csproj");
        File.WriteAllText(file,"<Project />");
        try
        {
            var job=new TestCommand(file);
            var plan=job.Plan(dir.FullName);
            Assert.False(plan.UseShellExecute);
            Assert.Equal("dotnet.exe",Path.GetFileName(plan.FileName));
            Assert.Equal(file,plan.ArgumentList[1]);
            Assert.Contains("--no-build",plan.ArgumentList);
            Assert.Contains("--no-restore",plan.ArgumentList);
            int prompts=0;
            Assert.Null(await job.Run(description=>{
                Assert.Contains(file,description);
                prompts++;
                return false;
            },default));
            Assert.Equal(1,prompts);
            using var cancel=new CancellationTokenSource();
            cancel.Cancel();
            await Assert.ThrowsAnyAsync<OperationCanceledException>(()=>job.Run(_=>true,cancel.Token));
        }
        finally{File.Delete(file);dir.Delete();}
    }
}
