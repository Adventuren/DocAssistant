# Document Q&A Assistant with Citations and Human Hand-off

An AI assistant that answers customer questions **only from a company's own documents**, cites the exact source for every answer, and **hands uncertain or out-of-scope questions to a person by email** instead of guessing. Every answer and hand-off is logged.

Built with **ASP.NET Core 8** and an **OpenAI-compatible API**, using retrieval-augmented generation (RAG).

> **This is a demo project.** Brightline Property Management and its policy documents are fictional sample data. It runs locally and has not been deployed for a real business. Without an API key it runs in demo mode; add a key to get full AI answers.

![screenshot](screenshot2.png)

## Features

- 📄 **Answers from your documents.** Drop Markdown or text files into `Documents/` and they're indexed on startup.
- 🔎 **Source citations.** Each answer shows which document and section it came from.
- 🙋 **Human hand-off.** If no relevant section is found, the AI judges the sources insufficient, or the AI service fails, the question is emailed to a person and never answered with a guess.
- 🧾 **Complete log.** Every question, answer, source, hand-off reason and response time is written to `logs/answers.jsonl`, with a built-in log page (`/logs.html`).
- 💸 **Low running cost.** Only the top 4 relevant sections are sent to the model, keeping prompts small. Keyword retrieval (BM25) needs no vector database.
- 🧪 **Demo mode.** Runs without an API key, returning the best-matching section.

## How it works

1. **Retrieve:** the question is matched against document sections with BM25 relevance scoring.
2. **Gate:** if the best match is below a confidence threshold, the question goes straight to a person.
3. **Answer:** the top sections are sent to the LLM with strict rules: answer only from the sources, cite them as `[S1]`, `[S2]`, or reply `HANDOFF` if they don't cover the question.
4. **Validate:** answers without a valid citation are treated as uncertain and handed off.
5. **Log:** the result is appended to the log.

## Tech stack

C# · .NET 8 · ASP.NET Core Minimal APIs · BM25 retrieval · OpenAI-compatible Chat Completions · System.Net.Mail · HTML/CSS/JavaScript

## Run it locally

Requires the [.NET 8 SDK](https://dotnet.microsoft.com/download).

```bash
git clone https://github.com/Adventuren/DocAssistant.git
cd DocAssistant
dotnet run
```

Open the URL shown in the terminal. The log is at `/logs.html`.

### Enable AI answers

```bash
dotnet user-secrets init
dotnet user-secrets set "OpenAI:ApiKey" "your-key"
```

Works with OpenAI, Azure OpenAI, or any OpenAI-compatible provider. Set `OpenAI:Endpoint` and `OpenAI:Model` in `appsettings.json`.

### Enable hand-off emails

Set `Handoff:ToEmail` and the `Smtp` section in `appsettings.json`, and store the SMTP password as a secret:

```bash
dotnet user-secrets set "Smtp:Password" "your-smtp-password"
```

Without SMTP settings, hand-offs are still logged, just not emailed.

## Adapting it for a client

1. Replace the files in `Documents/` with the client's policies, FAQs or manuals (use `#` for the title and `##` for sections).
2. Tune `Retrieval:MinScore` if it hands off too often or too rarely.
3. Update the branding in `wwwroot/index.html`.

## Project structure

```
Program.cs                  – app setup and API endpoints
Services/DocumentStore.cs   – document loading, chunking and BM25 search
Services/AnswerService.cs   – retrieval, LLM call, citation validation, hand-off logic
Services/HandoffService.cs  – email hand-off to a person
Services/AnswerLog.cs       – JSON Lines answer log
Documents/                  – knowledge base (sample policies)
wwwroot/                    – chat page and log page
```
