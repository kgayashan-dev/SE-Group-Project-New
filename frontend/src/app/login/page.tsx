// Renders the login page and coordinates its data-loading and user actions.
import { Suspense } from 'react';
import LoginComponent from '@/components/LoginComponent';

// Renders the login page interface and coordinates its data and user interactions.
export default function LoginPage() {
  return (
    // Suspense is used to handle the loading state of the LoginComponent.
    //  While the component is being loaded, a spinner is displayed in the center of the screen.
    //  Once the component is ready, it will be rendered in place of the spinner.
    <Suspense
      fallback={
        <div className="min-h-screen flex items-center justify-center">
          <div className="animate-spin rounded-full h-12 w-12 border-b-2 border-blue-500" />
        </div>
      }
    >
      <LoginComponent />
    </Suspense>
  );
}
