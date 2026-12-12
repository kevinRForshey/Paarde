using Newtonsoft.Json.Linq;
using Paarde.Core.Helpers;

namespace Paarde.Core.Tests.Helpers;

public class ToolActivityDescriberTests
{
    [Theory]
    [InlineData("Read", "{\"file_path\":\"/a.cs\"}", "Reading `/a.cs`")]
    [InlineData("Edit", "{\"file_path\":\"/a.cs\"}", "Editing `/a.cs`")]
    [InlineData("MultiEdit", "{\"file_path\":\"/a.cs\"}", "Editing `/a.cs`")]
    [InlineData("Write", "{\"file_path\":\"/a.cs\"}", "Writing `/a.cs`")]
    [InlineData("Bash", "{\"command\":\"dotnet test\"}", "Running `dotnet test`")]
    public void Describe_NamesTheAction(string tool, string input, string expected)
    {
        Assert.Equal(expected, ToolActivityDescriber.Describe(tool, JObject.Parse(input)));
    }
}
