namespace ArggonStores.Web.Models;

public class ApiResponse<T>
{
    public T? Data { get; set; }
    public bool Success { get; set; }
    public string? Message { get; set; }
}

public class ApiError : Exception
{
    public int Status { get; }

    public ApiError(int status, string message) : base(message)
    {
        Status = status;
    }
}

public class StockVersionResponse
{
    public string? StockVersion { get; set; }
}


