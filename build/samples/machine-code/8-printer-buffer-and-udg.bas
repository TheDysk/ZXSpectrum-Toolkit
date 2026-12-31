' MACHINE CODE IN THE PRINTER BUFFER AND THE UDG AREA
' Two favourite places for short routines: 23296 to 23551, and 65368 to 65535. Compiled programs leave both alone.
' On 128K models the first one belongs to the ROM, so the compiler warns about it there.
'
'   23296  LD BC,1234 : RET
'   65368  LD BC,5678 : RET
10 RESTORE 9000
20 FOR i=0 TO 3: READ b: POKE 23296+i,b: NEXT i
30 FOR i=0 TO 3: READ b: POKE 65368+i,b: NEXT i
40 LET a$="Strings and sums in between: ": PRINT a$;SQR 2
50 PRINT "Printer buffer: ";USR 23296
60 PRINT "UDG area:       ";USR 65368
9000 DATA 1,210,4,201
9010 DATA 1,46,22,201
