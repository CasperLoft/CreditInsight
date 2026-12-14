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

    [Theory]
    [InlineData("Sofie Nielsen", "Sofie")]
    [InlineData("MIKKEL HANSEN", "Mikkel")]
    [InlineData("søren kierkegaard", "Søren")]
    [InlineData("ANNE-SOFIE JENSEN", "Anne-Sofie")]
    [InlineData("McKenzie Ørsted", "McKenzie")]
    [InlineData("Sofie Nielsen, Mikkel Sørensen", "Sofie")]
    [InlineData("  Sofie", "Sofie")]
    [InlineData("A/S Hansen ApS", null)]
    [InlineData("J. Hansen", null)]
    [InlineData("1234 5678", null)]
    [InlineData("", null)]
    [InlineData(null, null)]
    public void FirstName_GivesTheFirstNameToGreetBy(string? holderName, string? expected) =>
        Assert.Equal(expected, AccountHolderName.FirstName(holderName));
}
