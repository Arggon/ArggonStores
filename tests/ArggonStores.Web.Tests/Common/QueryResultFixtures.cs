namespace ArggonStores.Web.Tests.Common;

public static class QueryResultFixtures
{
    public static QueryResult<T> Success<T>(T? data, int totalPages = 0) =>
        new(data, isLoading: false, isError: false, error: null, totalPages, statusCode: null);

    public static QueryResult<T> Failure<T>(string error, int? statusCode = null) =>
        new(default, isLoading: false, isError: true, error: error, totalPages: 0, statusCode: statusCode);

    public static QueryResult<T> Loading<T>() =>
        new(default, isLoading: true, isError: false, error: null, totalPages: 0, statusCode: null);
}
