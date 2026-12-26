namespace Core.Specifications;

public class PagingParams
{
    private const int MaxPageSize = 50;

    private int _pageIndex = 1;
    public int PageIndex
    {
        get => _pageIndex;
        set => _pageIndex = Math.Max(value, 1);
    }

    private int _pageSize = 6;
    public int PageSize
    {
        get => _pageSize;
        set => _pageSize = Math.Clamp(value, 1, MaxPageSize);
    }
}
