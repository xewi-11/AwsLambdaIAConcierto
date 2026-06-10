using Amazon.Lambda.APIGatewayEvents;
using Amazon.Lambda.Core;
using Amazon.SecretsManager;
using Amazon.SecretsManager.Model;
using OpenAI;
using OpenAI.Chat;
using System.ClientModel;
using System.Text.Json;


// Habilita la serialización JSON para los eventos de Lambda
[assembly: LambdaSerializer(typeof(Amazon.Lambda.Serialization.SystemTextJson.DefaultLambdaJsonSerializer))]

namespace AwsLambdaIAConcierto
{
    public class Function
    {
        // 1. Nombres actualizados según tu captura de pantalla
        private const string SecretName = "secretosExamenConciertos";
        private const string Region = "us-east-1"; // Extraído del ARN de la imagen

        private const string DeploymentName = "gpt-4.1";

        public async Task<APIGatewayProxyResponse> FunctionHandler(APIGatewayProxyRequest request, ILambdaContext context)
        {
            try
            {
                // Extraer la pregunta del Body del API Gateway
                var body = JsonSerializer.Deserialize<RequestBody>(request.Body ?? "{}");
                var question = body?.Pregunta;

                if (string.IsNullOrWhiteSpace(question))
                {
                    return CreateResponse(400, "La pregunta no puede estar vacía.");
                }

                // 2. Recuperar el secreto de AWS (Nos devolverá un string en formato JSON)
                string secretJson = await GetSecretAsync();

                // 3. Deserializar el JSON a un Diccionario para extraer las claves fácilmente
                var secretos = JsonSerializer.Deserialize<Dictionary<string, string>>(secretJson);

                if (secretos == null || !secretos.ContainsKey("ApiKey") || !secretos.ContainsKey("urlPacoIa"))
                {
                    return CreateResponse(500, "Error: No se encontraron 'api-key' o 'url-paco' en Secrets Manager.");
                }

                // Extraemos los valores de tu captura
                string apiKey = secretos["ApiKey"];
                string endpointUrl = secretos["urlPacoIa"];

                // 4. Configurar el cliente de OpenAI usando los datos del secreto
                ChatClient client = new(
                    credential: new ApiKeyCredential(apiKey),
                    model: DeploymentName,
                    options: new OpenAIClientOptions()
                    {
                        Endpoint = new Uri(endpointUrl) // Usamos la URL recuperada
                    });

                // 5. Realizar la consulta a la IA de forma asíncrona
                ChatCompletion completion = await client.CompleteChatAsync(
                [
                     new SystemChatMessage("Eres un ayudante para un examen de programación y experto en conciertos."),
                     new UserChatMessage(question)
                ]);

                // 6. Devolver la respuesta al cliente
                string iaMessage = completion.Content[0].Text;
                var responseBody = new { respuesta = iaMessage, modelo = completion.Model };

                return CreateResponse(200, JsonSerializer.Serialize(responseBody));
            }
            catch (Exception ex)
            {
                context.Logger.LogError($"Error interno: {ex.Message}");
                return CreateResponse(500, "Ocurrió un error al procesar tu solicitud.");
            }
        }

        // Método auxiliar para conectarse a AWS Secrets Manager
        private async Task<string> GetSecretAsync()
        {
            IAmazonSecretsManager client = new AmazonSecretsManagerClient(Amazon.RegionEndpoint.GetBySystemName(Region));
            GetSecretValueRequest request = new GetSecretValueRequest
            {
                SecretId = SecretName
            };

            GetSecretValueResponse response = await client.GetSecretValueAsync(request);

            // Devuelve el JSON tal cual está en AWS: {"url-paco":"...","api-key":"..."}
            return response.SecretString;
        }

        // Método auxiliar para construir la respuesta HTTP para API Gateway
        private APIGatewayProxyResponse CreateResponse(int statusCode, string body)
        {
            return new APIGatewayProxyResponse
            {
                StatusCode = statusCode,
                Body = body,
                Headers = new Dictionary<string, string>
                {
                    { "Content-Type", "application/json" },
                    { "Access-Control-Allow-Origin", "*" } // Necesario si llamas desde JavaScript/Navegador
                }
            };
        }
    }

    // Clase para mapear el JSON de entrada
    public class RequestBody
    {
        public string Pregunta { get; set; }
    }
}