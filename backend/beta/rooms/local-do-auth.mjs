// Service binding of the local in-memory fixture; never include in deployment.
export default { fetch(request) {
  const token = request.headers.get("authorization");
  if (token === "Bearer local-alice") return Response.json({id:"alice",trophies:1000});
  if (token === "Bearer local-bob") return Response.json({id:"bob",trophies:1040});
  return new Response(null, {status:401});
} };
