namespace WhereIsMyMoney.Shared.Results;

public class Result
{
    public bool IsSuccess { get; }
    public Exception? Error { get; }

    protected Result(bool isSuccess, Exception? error)
    {
        IsSuccess = isSuccess;
        Error = error;
    }

    public static Result Success() => new(true, null);
    public static Result Failure(Exception error) => new(false, error);
}

public class Result<T> : Result
{
    public T? Value { get; }

    private Result(T value) : base(true, null) { Value = value; }
    private Result(Exception error) : base(false, error) { }

    public static Result<T> Success(T value) => new(value);
    public new static Result<T> Failure(Exception error) => new(error);
}
