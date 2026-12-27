using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.Data.SqlClient;
using StockMind.Data;

namespace StockMind;

public sealed class DatabaseBusyFilter(ILogger<DatabaseBusyFilter> logger) : IExceptionFilter
{
    public void OnException(ExceptionContext context)
    {
        if (context.Exception is not CommerceBusyException
            && context.Exception is not SqlException { Number: -2 or 1205 or 1222 or 50001 }) return;
        logger.LogWarning("A database operation was busy. Request {RequestId}", context.HttpContext.TraceIdentifier);
        context.HttpContext.Response.Headers.RetryAfter = "3";
        context.HttpContext.Response.Headers.CacheControl = "no-store";
        context.Result = new ViewResult { ViewName = "~/Views/Shared/DatabaseBusy.cshtml", StatusCode = 503 };
        context.ExceptionHandled = true;
    }
}
