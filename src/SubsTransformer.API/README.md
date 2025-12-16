# SubsTransformer.API

Future home for SubsTransformer's cloud API.

## Status

This is a **stub project** for future REST/gRPC API integration. No implementation is currently provided.

## Planned Features

- **Cloud-based Translation Endpoints**: REST API for translating subtitles
- **Batch Processing**: Queue-based processing for large subtitle collections
- **Webhook Callbacks**: Notifications for long-running translation jobs
- **Authentication**: API key and OAuth2 authentication
- **Rate Limiting**: Quota management and usage tracking
- **Multi-format Support**: SRT, ASS/SSA, VTT, and more

## Future API Design

```http
POST /api/v1/translate
Content-Type: application/json

{
  "content": "1\n00:00:01,000 --> 00:00:05,000\nHello, World!",
  "sourceLanguage": "en",
  "targetLanguage": "pl",
  "format": "srt"
}
```

## Contributing

This project is not yet active. Contributions will be welcome once development begins.
