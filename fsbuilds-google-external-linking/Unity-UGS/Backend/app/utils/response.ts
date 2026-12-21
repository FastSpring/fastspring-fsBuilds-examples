// The response shape the handlers in app/handler return; server.ts unwraps it
// for Express.
export function createResponse(body: any, status: number) {
  return {
    statusCode: status,
    headers: {
      'Access-Control-Allow-Origin': '*',
      'Access-Control-Allow-Methods': 'OPTIONS,POST,GET,PUT'
    },
    body: JSON.stringify(body),
    isBase64Encoded: false
  };
}
