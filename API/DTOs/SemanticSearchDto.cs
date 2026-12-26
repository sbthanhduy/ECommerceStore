using System.ComponentModel.DataAnnotations;

namespace API.DTOs;

public class SemanticSearchDto
{
    [StringLength(200, MinimumLength = 1)]
    public required string SearchText { get; set; }
}
