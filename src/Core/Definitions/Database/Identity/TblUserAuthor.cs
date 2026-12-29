namespace Definitions.Database;

/// <summary>Many-to-many link between a login user and the author pseudonyms they manage.</summary>
public class TblUserAuthor
{
	public UniqueObjectId UserId { get; set; }
	public TblUser? User { get; set; }
	public UniqueObjectId AuthorId { get; set; }
	public TblAuthor? Author { get; set; }
}
