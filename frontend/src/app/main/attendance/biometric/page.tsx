import { redirect } from "next/navigation";

export default function BiometricRedirectPage() {
  redirect("/main/attendance/biometric-logs");
}
