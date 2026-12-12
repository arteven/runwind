using System.Text;
using Runwind.Core.WarcraftLogs;
using Runwind.Testing;
using Shouldly;

namespace Runwind.Core.Tests;

public class WarcraftLogsReportParserTests
{
    private static byte[] Json(string text) => Encoding.UTF8.GetBytes(text);

    [Fact]
    public void The_fights_of_a_report_are_read_with_what_the_match_rule_needs()
    {
        var report = new WarcraftLogsReportJson
        {
            Fights = [new WarcraftLogsReportJson.Fight(3, KeystoneLevel: 24, KeystoneTime: 1707217, Zone: "Den of Nalorakk", Start: 1000, End: 1801000)],
        };

        var read = WarcraftLogsReportParser.ReadFights(WarcraftLogsReportJson.Bytes(report.FightsAnswer()));

        read.ShouldBeOfType<ReportRead.Fights>().Items.ShouldBe([new ReportFight(3, 10, 24, 1707217, "Den of Nalorakk", 1000, 1801000)]);
    }

    [Fact]
    public void A_fight_without_a_keystone_is_read_with_nulls()
    {
        var body = Json("""{"data":{"reportData":{"report":{"fights":[{"id":1,"difficulty":null,"keystoneLevel":null,"keystoneTime":null,"startTime":0,"endTime":10,"name":"Boss","gameZone":null}]}}}}""");

        WarcraftLogsReportParser.ReadFights(body).ShouldBeOfType<ReportRead.Fights>().Items.ShouldBe([new ReportFight(1, null, null, null, "Boss", 0, 10)]);
    }

    [Fact]
    public void A_private_report_is_told_from_one_that_does_not_exist()
    {
        WarcraftLogsReportParser.ReadFights(WarcraftLogsReportJson.Bytes(WarcraftLogsReportJson.PrivateAnswer())).ShouldBeOfType<ReportRead.Private>();
        WarcraftLogsReportParser.ReadFights(WarcraftLogsReportJson.Bytes(WarcraftLogsReportJson.NotFoundAnswer())).ShouldBeOfType<ReportRead.NotFound>();
    }

    [Fact]
    public void Any_other_error_is_unreadable_and_says_what_it_was()
    {
        var read = WarcraftLogsReportParser.ReadFights(Json("""{"errors":[{"message":"Cannot query field \"nope\""}]}"""));

        read.ShouldBeOfType<ReportRead.Unreadable>().Reason.ShouldContain("Cannot query field");
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("[]")]
    [InlineData("""{"data":{}}""")]
    public void An_answer_that_is_not_the_fights_is_unreadable(string body)
    {
        WarcraftLogsReportParser.ReadFights(Json(body)).ShouldBeOfType<ReportRead.Unreadable>();
    }

    [Fact]
    public void An_answer_without_errors_has_no_failure()
    {
        WarcraftLogsReportParser.ReadFailure(WarcraftLogsReportJson.Bytes(WarcraftLogsReportJson.EventsAnswer(null))).ShouldBeNull();
    }

    [Fact]
    public void The_next_page_is_where_the_next_request_starts_and_the_last_page_has_none()
    {
        WarcraftLogsReportParser.ReadNextPage(WarcraftLogsReportJson.Bytes(WarcraftLogsReportJson.EventsAnswer(123456))).ShouldBe(123456);
        WarcraftLogsReportParser.ReadNextPage(WarcraftLogsReportJson.Bytes(WarcraftLogsReportJson.EventsAnswer(null))).ShouldBeNull();
    }

    [Fact]
    public void The_points_budget_is_read_when_the_answer_reports_it()
    {
        var limit = WarcraftLogsReportParser.ReadRateLimit(WarcraftLogsReportJson.Bytes(new WarcraftLogsReportJson().FightsAnswer()));

        limit.ShouldBe(new RateLimit(12.5, 3600, TimeSpan.FromSeconds(1800)));
        WarcraftLogsReportParser.ReadRateLimit(Json("{}")).ShouldBeNull();
        WarcraftLogsReportParser.ReadRateLimit(Json("nope")).ShouldBeNull();
    }
}
