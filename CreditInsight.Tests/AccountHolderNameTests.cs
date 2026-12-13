using CreditInsight.Application.OpenBanking;

namespace CreditInsight.Tests;

public sealed class AccountHolderNameTests
{
    [Theory]
    [InlineData("""{"accounts":[{"uid":"a","name":"Sofie Nielsen"}]}""", "Sofie Nielsen")]
    [InlineData("""{"accounts":[{"uid":"a","name":" Sofie Nielsen "},{"uid":"b","name":"sofie nielsen"}]}""", "Sofie Nielsen")]
    [InlineData("""{"accounts":[{"uid":"a","name":"Sofie Nielsen"},{"uid":"b","name":"Mikkel Sørensen"}]}""", "Sofie Nielsen, Mikkel Sørensen")]
    [InlineData("""{"accounts":[{"uid":"a"},{"uid":"b","name":""},{"uid":"c","name":7},"d"]}""", null)]
    [InlineData("""{"session_id":"s"}""", null)]
    [InlineData("""[]""", null)]
    [InlineData("""not json""", null)]
    public void FromSession_ReadsDistinctAccountNames(string session, string? expected) =>
        Assert.Equal(expected, AccountHolderName.FromSession(session));

    [Fact]
    public void FromSession_TruncatesToTheColumnLength()
    {
        var name = AccountHolderName.FromSession($$"""{"accounts":[{"name":"{{new string('a', 300)}}"}]}""");

        Assert.Equal(AccountHolderName.MaxLength, name!.Length);
        Assert.EndsWith("…", name);
    }
}
