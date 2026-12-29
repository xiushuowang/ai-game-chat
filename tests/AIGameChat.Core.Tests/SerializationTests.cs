using AIGameChat.Core;
using Newtonsoft.Json;
using Xunit;

public class SerializationTests
{
    [Fact]
    public void ChatMessage_SerializesLowercaseRoleAndContent()
    {
        string json = JsonConvert.SerializeObject(new ChatMessage("system", "hi"));
        Assert.Contains("\"role\":\"system\"", json);
        Assert.Contains("\"content\":\"hi\"", json);
        Assert.DoesNotContain("\"Role\"", json);
        Assert.DoesNotContain("\"Content\"", json);
    }
}
