using EducationExam.Application.Features.Ai;

namespace EducationExam.Tests.Ai;

public class QuestionGenerationParsingTests
{
    private const string Envelope =
        """{"questions":[{"text":"Soru?","options":{"A":"a1","B":"b1","C":"c1","D":"d1","E":"e1"},"correctOption":"C","explanation":"Çünkü."}]}""";

    [Fact]
    public void Parse_reads_envelope_inside_markdown_fence()
    {
        var items = QuestionGenerationService.Parse("Tabii, işte sorular:\n```json\n" + Envelope + "\n```");

        Assert.NotNull(items);
        var q = Assert.Single(items);
        Assert.Equal("Soru?", q.Text);
        Assert.Equal("c1", q.Options!.C);
    }

    [Fact]
    public void Parse_reads_bare_array()
    {
        var items = QuestionGenerationService.Parse("""[{"text":"S","options":{"A":"1","B":"2","C":"3","D":"4","E":"5"},"correctOption":"A","explanation":"x"}]""");
        Assert.Single(items!);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("üzgünüm, yardımcı olamam")]
    [InlineData("{\"questions\": [ {\"text\": ")]
    public void Parse_returns_null_for_invalid_content(string? content) =>
        Assert.Null(QuestionGenerationService.Parse(content));

    [Fact]
    public void Parse_accepts_options_array_and_other_array_key()
    {
        var items = QuestionGenerationService.Parse(
            """{"sorular":[{"text":"S","options":["1","2","3","4","5"],"correctOption":"B","explanation":"x"},]}""");

        var q = Assert.Single(items!);
        Assert.Equal("2", q.Options!.B);
        Assert.Equal("5", q.Options.E);
    }

    [Fact]
    public void Parse_skips_malformed_items_and_keeps_the_rest()
    {
        var items = QuestionGenerationService.Parse(
            """{"questions":[{"text":"Bad","options":{"A":"1"},"correctOption":3},{"text":"Good","options":{"A":"1","B":"2","C":"3","D":"4","E":"5"},"correctOption":"A","explanation":"x"}]}""");

        Assert.Equal("Good", Assert.Single(items!).Text);
    }

    [Fact]
    public void Empty_list_and_truncation_get_distinct_messages()
    {
        Assert.Empty(QuestionGenerationService.Parse("""{"questions":[]}""")!);
        Assert.Contains("hiç soru", QuestionGenerationService.DescribeParseFailure([], "stop"));
        Assert.Contains("yarıda kesildi", QuestionGenerationService.DescribeParseFailure(null, "length"));
        Assert.Contains("JSON", QuestionGenerationService.DescribeParseFailure(null, "stop"));
        Assert.Null(QuestionGenerationService.DescribeParseFailure(QuestionGenerationService.Parse(Envelope), "stop"));
    }

    [Fact]
    public void Shuffle_keeps_correct_answer_text()
    {
        var q = QuestionGenerationService.Parse(Envelope)![0];
        var letters = new HashSet<string>();
        for (var i = 0; i < 200; i++)
        {
            var item = QuestionGenerationService.ToImportItem(q, 5, 2);
            var o = item.Options!;
            var byLetter = new Dictionary<string, string?> { ["A"] = o.A, ["B"] = o.B, ["C"] = o.C, ["D"] = o.D, ["E"] = o.E };
            Assert.Equal("c1", byLetter[item.CorrectOption!]);
            Assert.Equal(new[] { "a1", "b1", "c1", "d1", "e1" }, byLetter.Values.Order());
            Assert.Equal(5, item.CategoryId);
            Assert.Equal((byte)2, item.DifficultyId);
            letters.Add(item.CorrectOption!);
        }
        Assert.True(letters.Count >= 4, "correct letter should vary after shuffling");
    }

    [Fact]
    public void Options_referring_to_letters_are_not_shuffled()
    {
        var q = QuestionGenerationService.Parse(
            """{"questions":[{"text":"S","options":{"A":"x","B":"y","C":"z","D":"A ve B","E":"Hiçbiri"},"correctOption":"D","explanation":"e"}]}""")![0];

        var item = QuestionGenerationService.ToImportItem(q, 1, 1);

        Assert.Equal("D", item.CorrectOption);
        Assert.Equal("A ve B", item.Options!.D);
    }
}
