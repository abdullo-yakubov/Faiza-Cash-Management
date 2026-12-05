using FaizaDistribution.Infrastructure;
using Microsoft.AspNetCore.Http;
using Xunit;

namespace FaizaDistribution.UnitTests;

public sealed class FinancialDutyPolicyTests
{
    [Theory]
    [InlineData("/api/finance/bank-transactions")]
    [InlineData("/api/finance/payment-requests/1/post")]
    [InlineData("/api/finance/statements/import")]
    [InlineData("/api/integration/v1/settlements")]
    [InlineData("/api/operations/1/post")]
    [InlineData("/api/transfers")]
    [InlineData("/api/settlements")]
    [InlineData("/api/approvals/1/approve")]
    [InlineData("/api/shifts")]
    [InlineData("/api/representative-receipts")]
    public void AdminWithoutFinancialRoleCannotMutateFinancialRoutes(string path) =>
        Assert.True(FinancialDutyPolicy.Denies("POST", new PathString(path), ["admin"], true));

    [Theory]
    [InlineData("accountant")]
    [InlineData("cashier")]
    [InlineData("manager")]
    public void CombinedRolesProceedToEndpointAuthorization(string role) =>
        Assert.False(FinancialDutyPolicy.Denies("POST", "/api/finance/bank-transactions", ["admin", role], true));

    [Fact]
    public void SafeReadsAndAdministrativeFunctionsRemainAvailable()
    {
        Assert.False(FinancialDutyPolicy.Denies("GET", "/api/finance/bank-accounts", ["admin"], true));
        Assert.False(FinancialDutyPolicy.Denies("POST", "/api/integration/v1/counterparties", ["admin"], true));
        Assert.False(FinancialDutyPolicy.Denies("POST", "/api/approval-limits", ["admin"], true));
        Assert.False(FinancialDutyPolicy.Denies("POST", "/api/finances-other", ["admin"], true));
        Assert.False(FinancialDutyPolicy.Denies("POST", "/api/finance/bank-transactions", ["admin"], false));
    }
}
