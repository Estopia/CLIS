import { handleAuthentication } from '@/lib/auth/handlers';

export function GET(request: Request) {
  return handleAuthentication(request);
}

export function POST(request: Request) {
  return handleAuthentication(request);
}
