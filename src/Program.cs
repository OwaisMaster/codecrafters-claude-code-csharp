using OpenAI;
using OpenAI.Chat;
using System.Diagnostics;
using System.ClientModel;
using System.ComponentModel;

if (args.Length < 2 || args[0] != "-p")
{
    throw new Exception("Usage: program -p <prompt>");
}

var prompt = args[1];

if (string.IsNullOrEmpty(prompt))
{
    throw new Exception("Prompt must not be empty");
}

var apiKey = Environment.GetEnvironmentVariable("OPENROUTER_API_KEY");
var baseUrl = Environment.GetEnvironmentVariable("OPENROUTER_BASE_URL") ?? "https://openrouter.ai/api/v1";

if (string.IsNullOrEmpty(apiKey))
{
    throw new Exception("OPENROUTER_API_KEY is not set");
}

var client = new ChatClient(
    model: "anthropic/claude-haiku-4.5",
    credential: new ApiKeyCredential(apiKey),
    options: new OpenAIClientOptions { Endpoint = new Uri(baseUrl) }
);

var readTool = ChatTool.CreateFunctionTool(
    "Read",
    "Read and return the contents of a file",
    BinaryData.FromObjectAsJson(new
    {
        type = "object",
        properties = new
        {
            file_path = new
            {
                type = "string",
                description = "Path to the file to read"
            }
        },
        required = new[] { "file_path" }
    })
);

var writeTool = ChatTool.CreateFunctionTool(
    "Write",
    "Write contents to a file",
    BinaryData.FromObjectAsJson(new
    {
        type = "object",
        properties = new
        {
            file_path = new
            {
                type = "string",
                description = "Path to the file to write"
            },
            content = new
            {
                type = "string",
                description = "Content to write to the file"
            }
        },
        required = new[] { "file_path", "content" }
    })
);

var bashTool = ChatTool.CreateFunctionTool(
    "Bash",
    "Execute a shell command",
    BinaryData.FromObjectAsJson(new
    {
        type = "object",
        properties = new
        {
            command = new
            {
                type = "string",
                description = "Bash command to execute"
            }
        },
        required = new[] { "command" }
    })
);

var chatCompletionOptions = new ChatCompletionOptions
{
    Tools = { readTool, writeTool, bashTool }
};

var messages = new List<ChatMessage> { new UserChatMessage(prompt) };

while (true)
{
    ChatCompletion response = client.CompleteChat(messages, chatCompletionOptions);
    messages.Add(new AssistantChatMessage(response));
    if (response.ToolCalls != null && response.ToolCalls.Count > 0)
    {
        foreach (var toolCall in response.ToolCalls)
        {
            if (toolCall.FunctionName == "Read")
            {
                var arugmentsJson = toolCall.FunctionArguments;
                var parsed = System.Text.Json.JsonSerializer.Deserialize<Dictionary<string, string>>(arugmentsJson);
                var filePath = parsed["file_path"];
                var fileContents = File.ReadAllText(filePath);
                messages.Add(new ToolChatMessage(toolCall.Id, fileContents));

            }
            if (toolCall.FunctionName == "Write")
            {
                var argumentsJson = toolCall.FunctionArguments;
                var parsed = System.Text.Json.JsonSerializer.Deserialize<Dictionary<string, string>>(argumentsJson);
                var filePath = parsed["file_path"];
                var content = parsed["content"];
                var directory = Path.GetDirectoryName(filePath);
                if (!string.IsNullOrEmpty(directory) && !Directory.Exists(directory))
                {
                    Directory.CreateDirectory(directory);
                }
                File.WriteAllText(filePath, content);
                messages.Add(new ToolChatMessage(toolCall.Id, "File written"));
            }
            if (toolCall.FunctionName == "Bash")
            {
                var argumentsJson = toolCall.FunctionArguments;
                var parsed = System.Text.Json.JsonSerializer.Deserialize<Dictionary<string, string>>(argumentsJson);
                var command = parsed["command"];

                var psi = new ProcessStartInfo
                {
                    FileName = "/bin/bash",
                    Arguments = $@"-c ""{command}""",
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    UseShellExecute = false,
                    CreateNoWindow = true
                };
                var process = new Process();
                process.StartInfo = psi;
                process.Start();
                var result = process.StandardOutput.ReadToEnd();
                process.WaitForExit();
                messages.Add(new ToolChatMessage(toolCall.Id, result));
            }
        }
    }
    else
    {
        Console.WriteLine(response.Content[0].Text);
        break;
    }
}


// You can use print statements as follows for debugging, they'll be visible when running tests.
Console.Error.WriteLine("Logs from your program will appear here!");
