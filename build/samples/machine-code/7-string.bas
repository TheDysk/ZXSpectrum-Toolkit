' MACHINE CODE IN A STRING
' On a Spectrum the first variable starts at the address in VARS (23627), and the text of a string is 3 bytes further on.
' The compiler answers PEEK 23627 and PEEK 23628 so that the same sum finds the text of the compiled string.
' The string must be the first variable that the program makes.
'
'   LD BC,42 : RET
10 LET m$=CHR$ 1+CHR$ 42+CHR$ 0+CHR$ 201
20 PRINT "The code returned ";USR (PEEK 23627+256*PEEK 23628+3)
