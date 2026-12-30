namespace Domain.Common;

public enum ErrorType
{
    None = 0,
    Validation = 1,
    NotFound = 2,
    Forbidden = 3,
    Conflict = 4
}

public class Result<T>
{
    public bool IsSuccess { get; }
    public bool IsFailure => !IsSuccess;
    public T? Value { get; }
    public ErrorType ErrorType { get; }
    public IReadOnlyList<string> Errors { get; }

    private Result(bool isSuccess, T? value, ErrorType errorType, IEnumerable<string> errors)
    {
        IsSuccess = isSuccess;
        Value = value;
        ErrorType = errorType;
        Errors = errors.ToList().AsReadOnly();
    }

    public static Result<T> Success(T value) => new(true, value, ErrorType.None, Array.Empty<string>());

    public static Result<T> Failure(IEnumerable<string> errors) =>
        new(false, default, ErrorType.Validation, errors);

    public static Result<T> Failure(string error) =>
        new(false, default, ErrorType.Validation, new[] { error });

    public static Result<T> Failure(ErrorType errorType, IEnumerable<string> errors) =>
        new(false, default, errorType == ErrorType.None ? ErrorType.Validation : errorType, errors);

    public static Result<T> Failure(ErrorType errorType, string error) =>
        new(false, default, errorType == ErrorType.None ? ErrorType.Validation : errorType, new[] { error });

    public static Result<T> NotFound(string error) =>
        new(false, default, ErrorType.NotFound, new[] { error });

    public static Result<T> Forbidden(string error) =>
        new(false, default, ErrorType.Forbidden, new[] { error });

    public static Result<T> Conflict(string error) =>
        new(false, default, ErrorType.Conflict, new[] { error });
}

