import 'server-only';
import { NextRequest, NextResponse } from 'next/server.js';
import { AuthError, type createBff } from './bff.ts';
import { readAuthConfiguration } from './configuration.ts';

type Bff = Awaited<ReturnType<typeof createBff>>;

export function authenticationReadiness(
  source: Readonly<Record<string, string | undefined>> = process.env,
) {
  try {
    return readAuthConfiguration(source).enabled ? ('unavailable' as const) : ('disabled' as const);
  } catch {
    return 'unavailable' as const;
  }
}

function json(body: object, status = 200) {
  return NextResponse.json(body, { status });
}

export async function handleAuthentication(
  request: Request,
  {
    source = process.env,
    bff,
  }: { source?: Readonly<Record<string, string | undefined>>; bff?: Bff } = {},
): Promise<NextResponse> {
  let response: NextResponse;
  const action = new URL(request.url).pathname;
  try {
    const method = new Map([
      ['/auth/sign-in', 'POST'],
      ['/auth/callback', 'GET'],
      ['/auth/session', 'GET'],
      ['/auth/sign-out', 'POST'],
    ]).get(action);
    if (!method) {
      response = json({ title: 'Not found', status: 404 }, 404);
    } else if (request.method !== method) {
      response = json({ title: 'Method not allowed', status: 405 }, 405);
      response.headers.set('Allow', method);
    } else {
      const configuration = readAuthConfiguration(source);
      if (!configuration.enabled) {
        response = json(
          { status: 'disabled', laboratoryAccess: 'unavailable' },
          action === '/auth/session' ? 200 : 503,
        );
      } else if (!bff) {
        response = json({ status: 'unavailable', laboratoryAccess: 'unavailable' }, 503);
      } else {
        const cookies = new NextRequest(request).cookies;
        const session = cookies.get('__Host-clis_session')?.value;
        const transaction = cookies.get('__Host-clis_signin')?.value;
        if (action === '/auth/session') {
          const result = await bff.sessionStatus(session);
          response =
            result.status === 'signed-in'
              ? json({
                  status: result.status,
                  expiresAt: result.expiresAt,
                  laboratoryAccess: 'unavailable',
                })
              : json({ status: 'signed-out', laboratoryAccess: 'unavailable' });
        } else {
          const result =
            action === '/auth/sign-in'
              ? await bff.beginSignIn(request, transaction)
              : action === '/auth/callback'
                ? await bff.finishSignIn(new URL(request.url), transaction, session)
                : await bff.signOut(request, session, transaction);
          response = NextResponse.redirect(result.redirectTo, 303);
          response.cookies.set(result.cookie);
          if (result.transactionCookie) response.cookies.set(result.transactionCookie);
        }
      }
    }
  } catch (error) {
    const status =
      error instanceof AuthError && error.code === 'invalid-request'
        ? 400
        : error instanceof AuthError && error.code === 'invalid-session'
          ? 401
          : 503;
    response = json({ title: 'Authentication request could not be completed', status }, status);
    if (action === '/auth/callback' && bff) {
      try {
        await bff.cancelSignIn(new NextRequest(request).cookies.get('__Host-clis_signin')?.value);
        response.cookies.set('__Host-clis_signin', '', {
          httpOnly: true,
          secure: true,
          sameSite: 'lax',
          path: '/',
          maxAge: 0,
        });
      } catch {
        response = json(
          { title: 'Authentication request could not be completed', status: 503 },
          503,
        );
      }
    }
  }
  response.headers.set('Cache-Control', 'no-store');
  response.headers.set('Pragma', 'no-cache');
  response.headers.set('Referrer-Policy', 'no-referrer');
  response.headers.set('X-Content-Type-Options', 'nosniff');
  return response;
}
