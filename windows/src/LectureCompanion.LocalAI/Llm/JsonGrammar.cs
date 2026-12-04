namespace LectureCompanion.LocalAI.Llm;

/// <summary>
/// Generic JSON-object grammar in GBNF form. Small quantized models routinely
/// answer with a top-level array or prose around the object; constraining the
/// sampler makes the response a syntactically valid JSON object every time.
/// Schema conformance is still validated separately by the lesson normalizer.
/// </summary>
public static class JsonGrammar
{
    public const string Root = "root";

    public const string Gbnf = """
        root   ::= object
        object ::= "{" ws ( string ":" ws value ( "," ws string ":" ws value )* )? "}" ws
        array  ::= "[" ws ( value ( "," ws value )* )? "]" ws
        value  ::= object | array | string | number | "true" ws | "false" ws | "null" ws
        string ::= "\"" ( [^"\\\n\r\t] | "\\" ( ["\\/bfnrt] | "u" [0-9a-fA-F] [0-9a-fA-F] [0-9a-fA-F] [0-9a-fA-F] ) )* "\"" ws
        number ::= ( "-"? ( "0" | [1-9] [0-9]* ) ) ( "." [0-9]+ )? ( [eE] ( "-" | "+" )? [0-9]+ )? ws
        ws     ::= ( [ \t\n\r] )*
        """;
}
