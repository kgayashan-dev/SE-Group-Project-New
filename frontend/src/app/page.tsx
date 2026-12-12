// Renders the app page and coordinates its data-loading and user actions.
import { redirect } from "next/navigation";

// Renders the root page interface and coordinates its data and user interactions.
export default function RootPage() {
  redirect("/login");
}
