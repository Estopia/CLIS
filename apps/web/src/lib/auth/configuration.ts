export type AuthConfiguration =
  | { enabled: false }
  | {
      enabled: true;
      tenantId: string;
      clientId: string;
      apiClientId: string;
      origin: string;
      issuer: string;
      redirectUri: string;
      scope: string;
    };

export type EnabledAuthConfiguration = Extract<AuthConfiguration, { enabled: true }>;

export class AuthConfigurationError extends Error {
  constructor() {
    super('Authentication configuration is invalid.');
    this.name = 'AuthConfigurationError';
  }
}

function identity(value: string | undefined): string {
  if (
    !value ||
    !/^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i.test(value) ||
    value === '00000000-0000-0000-0000-000000000000'
  ) {
    throw new AuthConfigurationError();
  }
  return value.toLowerCase();
}

export function readAuthConfiguration(
  source: Readonly<Record<string, string | undefined>> = process.env,
): AuthConfiguration {
  if (source.CLIS_AUTH_ENABLED === undefined || source.CLIS_AUTH_ENABLED === 'false') {
    return { enabled: false };
  }
  if (source.CLIS_AUTH_ENABLED !== 'true') throw new AuthConfigurationError();

  const tenantId = identity(source.CLIS_AUTH_TENANT_ID);
  const clientId = identity(source.CLIS_AUTH_CLIENT_ID);
  const apiClientId = identity(source.CLIS_AUTH_API_CLIENT_ID);
  if (new Set([tenantId, clientId, apiClientId]).size !== 3) throw new AuthConfigurationError();

  let origin: URL;
  try {
    origin = new URL(source.CLIS_AUTH_ORIGIN ?? '');
    if (
      origin.protocol !== 'https:' ||
      origin.origin !== source.CLIS_AUTH_ORIGIN ||
      origin.username ||
      origin.password
    ) {
      throw new AuthConfigurationError();
    }
  } catch {
    throw new AuthConfigurationError();
  }

  return {
    enabled: true,
    tenantId,
    clientId,
    apiClientId,
    origin: origin.origin,
    issuer: `https://login.microsoftonline.com/${tenantId}/v2.0`,
    redirectUri: `${origin.origin}/auth/callback`,
    scope: `openid api://${apiClientId}/clis.access`,
  };
}
