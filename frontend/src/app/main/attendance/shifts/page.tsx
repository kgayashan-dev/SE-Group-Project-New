import { redirect } from "next/navigation";

export default function AttendanceShiftsRedirectPage() {
  redirect("/main/hr/shift-assignments");
}
