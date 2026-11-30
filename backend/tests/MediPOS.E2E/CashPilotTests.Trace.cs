using Microsoft.Playwright;
using Npgsql;
using Xunit.Sdk;

namespace MediPOS.E2E;

public sealed partial class CashPilotTests
{
    private sealed class PilotTrace(ITestOutputHelper output)
    {
        private string _step = "SETUP_INPUT";
        private bool _failed;

        internal void Enter(string step)
        {
            _step = step;
            output.WriteLine("B02 DIAG " + _step + " START");
        }

        internal void Http(int status) => output.WriteLine("B02 DIAG " + _step + " HTTP " + Status(status));

        // The exception filter sees the initial failure before async disposal unwinds the stack.
        // Return false to preserve the original xUnit/Playwright exception and runner exit.
        internal bool RecordFirstFailure(Exception error)
        {
            if (!_failed)
            {
                _failed = true;
                var code = error.GetBaseException() switch
                {
                    PostgresException { SqlState: "23503" or "23505" or "23514" or "42501" or "40001" or "40P01" or "42703" or "42P01" } pg => "SQL_" + pg.SqlState,
                    PostgresException => "SQL_OTHER",
                    HttpRequestException { StatusCode: { } status } => "HTTP_" + Status((int)status),
                    HttpRequestException => "HTTP_OTHER",
                    XunitException => "ASSERT",
                    PlaywrightException => "BROWSER",
                    TimeoutException => "TIMEOUT",
                    OperationCanceledException => "CANCELLED",
                    _ => "OTHER",
                };
                output.WriteLine("B02 DIAG " + _step + " FAIL " + code);
            }
            return false;
        }

        private static string Status(int status) => status switch
        {
            200 => "200",
            201 => "201",
            204 => "204",
            400 => "400",
            401 => "401",
            403 => "403",
            404 => "404",
            409 => "409",
            429 => "429",
            >= 500 and <= 599 => "5XX",
            _ => "OTHER",
        };
    }
}
